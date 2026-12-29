using System;
using System.Collections.Concurrent;
using System.Linq;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.LastCall;

/// <summary>
/// Has a user started a title and not finished it? For a show Jellyfin has to count its episodes, so the answer is kept until that user plays something.
/// </summary>
public sealed class Unfinished : IDisposable
{
    private static readonly TimeSpan _keep = TimeSpan.FromMinutes(30);           // new episodes change the answer too
    private readonly ConcurrentDictionary<(Guid User, Guid Item), (DateTimeOffset Until, bool Started)> _known = [];
    private readonly IUserDataManager _userData;

    public Unfinished(IUserDataManager userData)
    {
        _userData = userData;
        _userData.UserDataSaved += OnSaved;
    }

    public bool Is(User user, BaseItem item)
    {
        if (_known.TryGetValue((user.Id, item.Id), out var known) && known.Until > DateTimeOffset.UtcNow)
        {
            return known.Started;
        }

        var started = item is Folder
            ? _userData.GetUserDataDto(item, user)?.PlayedPercentage is > 0 and < 100
            : _userData.GetUserData(user, item)?.PlaybackPositionTicks > 0;
        _known[(user.Id, item.Id)] = (DateTimeOffset.UtcNow + _keep, started);
        return started;
    }

    public void Dispose() => _userData.UserDataSaved -= OnSaved;

    private void OnSaved(object? sender, UserDataSaveEventArgs e)
    {
        foreach (var key in _known.Keys.Where(k => k.User == e.UserId))
        {
            _known.TryRemove(key, out _);
        }
    }
}
