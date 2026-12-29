using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall;

/// <summary>
/// How much room a title takes on disk, with every version of it, and a show with all its episodes.
/// Jellyfin has the size of every file in its database. A long show is still a lot of rows, so the sum is kept for some hours.
/// </summary>
public sealed class SizeBook(ILibraryManager library, ILogger<SizeBook> logger) : IDisposable
{
    private static readonly TimeSpan _keep = TimeSpan.FromHours(6);
    private static readonly TimeSpan _keepUnknown = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<Guid, (DateTimeOffset Until, long Bytes)> _known = [];
    private readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>The bytes of each title. One that isn't known is left out.</summary>
    public async Task<Dictionary<Guid, long>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Any(IsMissing))
        {
            // One at a time and never twice, also when the window is opened again before the first answer.
            await _one.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await Task.Run(() => Fill(ids, cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _one.Release();
            }
        }

        Dictionary<Guid, long> found = [];
        foreach (var id in ids)
        {
            if (_known.TryGetValue(id, out var size) && size.Bytes > 0)
            {
                found[id] = size.Bytes;
            }
        }

        return found;
    }

    public void Dispose() => _one.Dispose();

    private bool IsMissing(Guid id) => !_known.TryGetValue(id, out var size) || size.Until < DateTimeOffset.UtcNow;

    private void Fill(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        foreach (var id in ids.Where(IsMissing).ToList())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = 0L;
            try
            {
                bytes = library.GetItemById(id) is { } item ? Files(item).DistinctBy(f => f.Path ?? f.Id.ToString()).Sum(f => f.Size ?? 0) : 0;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogWarning(e, "The size of {Id} could not be worked out.", id);
            }

            _known[id] = (DateTimeOffset.UtcNow + (bytes > 0 ? _keep : _keepUnknown), bytes);
        }
    }

    private IEnumerable<BaseItem> Files(BaseItem item) => item switch
    {
        Series series => Episodes(series.Id),
        Season season => Episodes(season.SeriesId).Where(e => e is Episode episode && episode.SeasonId == season.Id),
        Video video => video.GetAllVersions(),
        _ => [item]
    };

    private IReadOnlyList<BaseItem> Episodes(Guid series) => library.GetItemList(new InternalItemsQuery
    {
        AncestorIds = [series],
        IncludeItemTypes = [BaseItemKind.Episode],
        IncludeAlternateVersions = true,
        IsVirtualItem = false,
        Recursive = true,
        DtoOptions = new DtoOptions(false) { EnableImages = false }
    });
}
