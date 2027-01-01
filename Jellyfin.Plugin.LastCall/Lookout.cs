using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.LastCall.Configuration;
using Jellyfin.Plugin.LastCall.Discord;
using Jellyfin.Plugin.LastCall.History;
using Jellyfin.Plugin.LastCall.Maintainerr;
using Jellyfin.Plugin.LastCall.Reports;
using Jellyfin.Plugin.LastCall.Votes;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall;

/// <summary>
/// Looks at the lists every quarter of an hour. It notices what has left, writes that into the history, and sends what waits for Discord.
/// Nothing a user does ever waits for this.
/// </summary>
public sealed class Lookout(
    MaintainerrClient maintainerr,
    VoteStore votes,
    ReportStore reports,
    HistoryStore history,
    SizeBook sizes,
    DiscordClient discord,
    ILibraryManager library,
    ILogger<Lookout> logger) : BackgroundService
{
    private static readonly TimeSpan _every = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan _afterDue = TimeSpan.FromDays(2);         // how long a title that was due may take to vanish from Jellyfin
    private static readonly TimeSpan _staleAsk = TimeSpan.FromDays(1);
    private static readonly HashSet<string> _watchable = new([".mkv", ".mp4", ".m4v", ".avi", ".mov", ".wmv", ".ts", ".m2ts", ".mpg", ".mpeg", ".webm", ".flv", ".ogv", ".iso", ".vob", ".strm"], StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _bell = new(0, 1);
    private readonly SemaphoreSlim _sending = new(1, 1);
    private DateTimeOffset _notBefore;

    /// <summary>Gets or sets how long a title has to stay gone before it counts as left.</summary>
    public TimeSpan Confirm { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Gets what went wrong with Discord the last time, for the settings page.</summary>
    public string? DiscordProblem { get; private set; }

    private static PluginConfiguration Settings => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    private static bool HasDiscord => DiscordClient.TryRead(Settings.DiscordWebhook, out _);

    /// <summary>Says that something waits to be sent. Returns at once.</summary>
    public void Ring()
    {
        try
        {
            _bell.Release();
        }
        catch (SemaphoreFullException)
        {
            // it rings already
        }
    }

    /// <summary>Puts a new ask in the outbox, if the server's owner wants to hear about those.</summary>
    public void Asked(BaseItem item)
    {
        if (Settings.DiscordAsked && HasDiscord)
        {
            history.Announce(News.Asked, item);
            Ring();
        }
    }

    /// <summary>A new report, if the server's owner wants to hear about those.</summary>
    public void Reported(Report report) => Tell(News.Reported, report, Settings.DiscordReported);

    /// <summary>There is a new copy of a reported title.</summary>
    public void Replaced(Report report) => Tell(News.Replaced, report, Settings.DiscordReplaced);

    /// <summary>One look at the lists.</summary>
    public async Task LookAsync(CancellationToken cancellationToken)
    {
        if (!MaintainerrClient.IsSetUp)
        {
            return;
        }

        var answer = await maintainerr.GetListsAsync(false, cancellationToken).ConfigureAwait(false);
        if (!answer.Ok)
        {
            return;                                                  // not knowing is not the same as an empty list
        }

        var now = DateTimeOffset.UtcNow;
        var leaving = LastCallService.Leaving(answer);
        var room = await sizes.GetAsync(leaving.Keys, cancellationToken).ConfigureAwait(false);
        var data = votes.Read();
        var old = history.Read().Seen;
        var replacing = reports.Read().Open.Values.Where(r => r.Work is not null).Select(r => r.ItemId).ToHashSet();
        Dictionary<Guid, Seen> seen = [];
        List<(Guid Id, Seen Title)> left = [];

        foreach (var (id, entry) in leaving)
        {
            if (library.GetItemById(id) is { } item)
            {
                seen[id] = Describe(item, room.TryGetValue(id, out var bytes) ? bytes : old.GetValueOrDefault(id)?.Size, data.Approved.ContainsKey(id), entry.LeavesAt);
            }
            else if (old.TryGetValue(id, out var was))
            {
                Judge(id, was);                                      // Maintainerr still lists it, but Jellyfin has it no more
            }
        }

        foreach (var (id, was) in old.Where(o => !leaving.ContainsKey(o.Key)))
        {
            if (library.GetItemById(id) is null)
            {
                Judge(id, was);
            }
            else if (!IsThere(was.Path) && RootIsThere(was))
            {
                seen[id] = was.With(off: was.OffSince ?? now);       // the files are gone, and Jellyfin will notice soon
            }
            else if (was.LeavesAt <= now.AddDays(1) && !data.Kept.ContainsKey(id) && now - (was.OffSince ?? now) < _afterDue)
            {
                seen[id] = was.With(off: was.OffSince ?? now);       // it was due, so it may be on its way out
            }

            // Everything else was taken off the list and stays. That is not a title that left.
        }

        var soon = leaving.Where(l => l.Value.LeavesAt is not null && LastCallService.DaysLeft(l.Value) <= 3 && seen.ContainsKey(l.Key)).ToList();
        var settings = Settings;
        var post = HasDiscord;
        history.Change(book =>
        {
            book.Seen = seen;
            foreach (var (id, title) in left)
            {
                HistoryStore.Add(book, new LogLine { At = now, What = Happening.Left, Name = title.Name, Year = title.Year, Size = title.Size, ByVote = title.ByVote });
                book.LeftCount++;
                book.LeftBytes += title.Size ?? 0;
                if (post && settings.DiscordLeft)
                {
                    HistoryStore.Queue(book, new Waiting { About = News.Left, Id = id, At = now, Name = title.Name, Year = title.Year, Size = title.Size });
                }
            }

            foreach (var gone in book.Announced.Where(a => !leaving.TryGetValue(a.Key, out var entry) || entry.AddedAt != a.Value).Select(a => a.Key).ToList())
            {
                book.Announced.Remove(gone);
            }

            if (post && settings.DiscordSoon)
            {
                foreach (var (id, entry) in soon.Where(s => !book.Announced.ContainsKey(s.Key)))
                {
                    book.Announced[id] = entry.AddedAt;
                    var title = seen[id];
                    HistoryStore.Queue(book, new Waiting { About = News.Soon, Id = id, At = now, Name = title.Name, Year = title.Year, Size = title.Size, LeavesAt = entry.LeavesAt });
                }
            }

            return true;
        });

        if (left.Count > 0)
        {
            var ids = left.Select(l => l.Id).ToHashSet();
            votes.Change(book =>
            {
                foreach (var id in ids)
                {
                    book.Approved.Remove(id);
                    book.Wishes.Remove(id);
                    book.LetGo.Remove(id);
                }

                return true;
            });
        }

        return;

        void Judge(Guid id, Seen was)
        {
            // Away together with its disk, renamed, replaced by a better copy, or about to be: none of these is gone.
            if (!RootIsThere(was) || replacing.Contains(id))
            {
                seen[id] = was.With(gone: null);
            }
            else if (IsThere(was.Path) || HasTwin(id, was))
            {
                return;
            }
            else if (was.GoneSince is { } since && now - since >= Confirm)
            {
                left.Add((id, was));
            }
            else
            {
                seen[id] = was.With(gone: was.GoneSince ?? now);
            }
        }
    }

    /// <summary>Sends what waits, with several titles in one message. A Discord that is slow or down only makes this take longer.</summary>
    public async Task SendAsync(CancellationToken cancellationToken)
    {
        await _sending.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            while (history.Read().Outbox.Count > 0 && DateTimeOffset.UtcNow >= _notBefore)
            {
                var address = Settings.DiscordWebhook;
                var now = DateTimeOffset.UtcNow;
                var open = votes.Read().Open;
                var reported = reports.Read().Open.Values.Select(r => r.Id).ToHashSet();
                List<Waiting> lines = [];
                var text = string.Empty;
                history.Change(book =>
                {
                    // Switched off meanwhile, taken back meanwhile, or too old to be news.
                    book.Outbox.RemoveAll(w => !HasDiscord || w.Sending || now - w.At > _staleAsk || (w.About == News.Asked && !open.ContainsKey(w.Id)) || (w.About == News.Reported && !reported.Contains(w.Id)));
                    if (book.Outbox.Count == 0)
                    {
                        return false;
                    }

                    var about = book.Outbox[0].About;
                    (text, lines) = Write(about, book.Outbox.Where(w => w.About == about).ToList());
                    foreach (var line in lines)
                    {
                        line.Sending = true;
                    }

                    return true;
                });

                if (lines.Count == 0)
                {
                    return;
                }

                var sent = await discord.SendAsync(address, text, cancellationToken).ConfigureAwait(false);
                DiscordProblem = sent.Problem;
                var done = lines.Select(l => (l.About, l.Id)).ToHashSet();
                history.Change(book =>
                {
                    if (sent.Ok || sent.Again is null)
                    {
                        return book.Outbox.RemoveAll(w => done.Contains((w.About, w.Id)));
                    }

                    foreach (var line in book.Outbox)
                    {
                        line.Sending = false;
                    }

                    return 0;
                });

                if (!sent.Ok)
                {
                    logger.LogWarning("A message to Discord was not sent. {Problem}", sent.Problem);
                    _notBefore = DateTimeOffset.UtcNow + (sent.Again ?? TimeSpan.Zero);
                }
            }
        }
        finally
        {
            _sending.Release();
        }
    }

    public override void Dispose()
    {
        _bell.Dispose();
        _sending.Dispose();
        base.Dispose();
    }

    /// <summary>Bytes as Jellyfin shows them, so 1 GB is 1024 MB.</summary>
    public static string Readable(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double size = bytes;
        var unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return size.ToString(size < 10 && unit > 2 ? "0.#" : "0", CultureInfo.InvariantCulture) + " " + units[unit];
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var next = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(2);  // Jellyfin has enough to do right after its start
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Until the next look, until something waits to be sent, or until Discord may be asked again.
                var until = _notBefore > DateTimeOffset.UtcNow && _notBefore < next ? _notBefore : next;
                var rang = await _bell.WaitAsync(TimeSpan.FromSeconds(Math.Max(1, (until - DateTimeOffset.UtcNow).TotalSeconds)), stoppingToken).ConfigureAwait(false);
                if (rang)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken).ConfigureAwait(false);          // several asks in a row become one message
                }

                if (DateTimeOffset.UtcNow >= next)
                {
                    next = DateTimeOffset.UtcNow + _every;
                    await LookAsync(stoppingToken).ConfigureAwait(false);
                }

                await SendAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Last Call's look at the lists failed. It tries again later.");
            }
        }
    }

    private void Tell(News about, Report report, bool wanted)
    {
        if (wanted && HasDiscord)
        {
            history.Announce(new Waiting { About = about, Id = report.Id, At = DateTimeOffset.UtcNow, Name = report.Name, Year = report.Year });
            Ring();
        }
    }

    private static (string Text, List<Waiting> Lines) Write(News about, List<Waiting> waiting)
    {
        StringBuilder text = new(about switch
        {
            News.Asked => "Someone asks to remove",
            News.Soon => "Leaving within three days",
            News.Reported => "Someone reports a problem",
            News.Replaced => "A new copy is in",
            _ => "No longer here"
        });
        List<Waiting> lines = [];
        foreach (var w in waiting)
        {
            var line = $"\n• **{DiscordClient.Plain(w.Name)}**{(w.Year is { } year ? $" ({year})" : string.Empty)}";
            if (w.IsShow && about == News.Asked)
            {
                line += " · the whole show";
            }

            if (w.LeavesAt is { } at)
            {
                var days = Math.Max(0, (int)Math.Ceiling((at - DateTimeOffset.UtcNow).TotalDays));
                line += days switch { 0 => " · last day", 1 => " · 1 day left", _ => $" · {days} days left" };
            }

            if (w.Size is { } size and > 0)
            {
                line += (about == News.Left ? " · freed " : " · ") + Readable(size);
            }

            if (lines.Count > 0 && !DiscordClient.Fits(text.Length + line.Length))
            {
                break;                                               // the rest goes into the next message
            }

            text.Append(line);
            lines.Add(w);
        }

        return (text.ToString(), lines);
    }

    // A show's folder can stay behind with only pictures and subtitles in it, so a folder counts only while there is something to watch in it.
    private static bool IsThere(string? path)
    {
        if (string.IsNullOrEmpty(path) || File.Exists(path))
        {
            return !string.IsNullOrEmpty(path);
        }

        return Directory.Exists(path) && Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Any(f => _watchable.Contains(Path.GetExtension(f)));
    }

    private static bool RootIsThere(Seen title)
    {
        if (string.IsNullOrEmpty(title.Root))
        {
            return true;
        }

        try
        {
            return Directory.Exists(title.Root) && Directory.EnumerateFileSystemEntries(title.Root).Any();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private bool HasTwin(Guid id, Seen title)
    {
        if (title.Numbers.Count == 0 || !Enum.TryParse<Jellyfin.Data.Enums.BaseItemKind>(title.Type, out var kind))
        {
            return false;
        }

        // In the same library only. A second copy in another one doesn't bring this one back.
        return library.GetItemList(new InternalItemsQuery { IncludeItemTypes = [kind], HasAnyProviderId = title.Numbers, Recursive = true, IsVirtualItem = false })
            .Any(i => i.Id != id && (string.IsNullOrEmpty(title.Root) || (i.Path?.StartsWith(title.Root, StringComparison.Ordinal) ?? false)));
    }

    private Seen Describe(BaseItem item, long? size, bool byVote, DateTimeOffset? leavesAt)
    {
        var path = item.Path;
        var root = string.IsNullOrEmpty(path) ? null : library.GetCollectionFolders(item).OfType<CollectionFolder>().SelectMany(f => f.PhysicalLocations)
            .Where(l => path.StartsWith(l, StringComparison.Ordinal) && !string.Equals(l, path, StringComparison.Ordinal)).MaxBy(l => l.Length);
        return new Seen
        {
            Name = HistoryStore.NameOf(item),
            Year = item.ProductionYear,
            Type = item.GetBaseItemKind().ToString(),
            Size = size,
            Path = path,
            Root = root,
            Numbers = item.ProviderIds.Where(p => !string.IsNullOrEmpty(p.Value) && p.Key is "Tmdb" or "Imdb" or "Tvdb").ToDictionary(p => p.Key, p => p.Value),
            ByVote = byVote,
            LeavesAt = leavesAt
        };
    }
}
