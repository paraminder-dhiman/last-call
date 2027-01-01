using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.LastCall.Api;
using Jellyfin.Plugin.LastCall.Arr;
using Jellyfin.Plugin.LastCall.Configuration;
using Jellyfin.Plugin.LastCall.History;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall.Reports;

/// <summary>
/// Reported copies: who may report what, what everyone sees of it, and how a copy is replaced.
/// Nothing is ever deleted without an admin, and never a file that the admin hasn't been shown.
/// </summary>
public sealed class ReportService(
    ReportStore store,
    ArrClient arr,
    HistoryStore history,
    Lookout lookout,
    ILibraryManager library,
    IUserManager users,
    IImageProcessor images,
    ILogger<ReportService> logger) : BackgroundService
{
    public const int MostNote = 200;

    private static readonly TimeSpan _news = TimeSpan.FromDays(7);
    private static readonly TimeSpan _patience = TimeSpan.FromHours(24);
    private static readonly TimeSpan _blocking = TimeSpan.FromMinutes(30);     // after that it is searched for without
    private static readonly TimeSpan _pressed = TimeSpan.FromSeconds(40);      // some servers in front of Jellyfin hang up after a minute
    private readonly SemaphoreSlim _one = new(1, 1);                           // one replacement at a time
    private readonly SemaphoreSlim _bell = new(0, 1);
    private readonly ConcurrentDictionary<Guid, Task<Outcome>> _checks = [];
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _asked = [];

    /// <summary>Gets or sets how long the app gets to start a search by itself before it is told to.</summary>
    public TimeSpan OwnSearch { get; set; } = TimeSpan.FromSeconds(6);

    private static PluginConfiguration Settings => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    // ---------- what a user sees ----------

    /// <summary>The reports in the window. An admin gets all of it, everyone else only what is wrong and where it stands.</summary>
    public void Fill(StateDto state, User user, bool admin)
    {
        var data = store.Read();
        state.Reports = Settings.Reports && (arr.IsSetUp(App.Radarr) || arr.IsSetUp(App.Sonarr));
        if (Settings.Reports || admin)
        {
            var known = admin ? users.GetUsers().Select(u => u.Id).ToHashSet() : [];
            foreach (var (key, report) in data.Open.OrderBy(r => r.Value.At))
            {
                var item = library.GetItemById<BaseItem>(report.ItemId, user);
                if (item is null && !admin && !(report.Seers.Contains(user.Id) && library.GetItemById(report.ItemId) is null))
                {
                    continue;                                        // not for this user's eyes
                }

                var dto = new ProblemDto { Id = report.Id, Name = report.Name, Year = report.Year, Type = report.Type, Gone = item is null };
                Picture(dto, item);
                dto.Reason = report.Reason.ToString();
                dto.Mine = report.Users.ContainsKey(user.Id);
                dto.Stage = (!admin && report.Stage == Stage.NotFound ? Stage.Replacing : report.Stage).ToString();
                dto.CanJoin = !admin && report.Stage == Stage.Open;
                if (admin)
                {
                    Describe(dto, key, report, data, known);
                    if (report.Copy is not { Known: true } && report.Stage == Stage.Open)
                    {
                        AskLater(key, report.Id);
                    }
                }

                state.Problems.Add(dto);
            }
        }

        foreach (var (key, ended) in data.Ended.Where(e => e.Value.Users.Contains(user.Id) && e.Value.At + _news > DateTimeOffset.UtcNow && !data.Open.ContainsKey(e.Key)).OrderByDescending(e => e.Value.At))
        {
            var item = library.GetItemById<BaseItem>(ended.ItemId, user) ?? Again(key, user);
            var dto = new DecidedDto { Id = ended.Id, Name = ended.Name, Year = ended.Year, Type = ended.Type, Verdict = ended.Ending.ToString(), Report = true, Gone = item is null, New = !ended.Seen.Contains(user.Id) };
            Picture(dto, item);
            state.Decided.Add(dto);
        }
    }

    /// <summary>What the page of one title needs.</summary>
    public void Fill(ItemDto dto, User user, bool admin, BaseItem item, bool leaving)
    {
        if (item is not (Movie or Season or Episode) || item.IsVirtualItem)
        {
            return;
        }

        dto.Name = NameOf(item);
        var data = store.Read();
        var key = KeyOf(item);
        var report = data.Open.GetValueOrDefault(key) ?? (item is Episode { Season: { } season } ? data.Open.GetValueOrDefault(KeyOf(season)) : null);
        if (data.Ended.TryGetValue(key, out var ended) && ended.Users.Contains(user.Id) && ended.At + _news > DateTimeOffset.UtcNow)
        {
            dto.Ended = ended.Ending.ToString();
        }

        if (!Settings.Reports)
        {
            return;
        }

        if (report is not null)
        {
            dto.Report = new ReportDto { Id = report.Id, Type = report.Type, Reason = report.Reason.ToString(), Mine = report.Users.ContainsKey(user.Id), CanJoin = !admin && report.Stage == Stage.Open, Stage = (report.Stage == Stage.NotFound ? Stage.Replacing : report.Stage).ToString() };
            return;
        }

        dto.CanReport = !leaving && arr.IsSetUp(AppOf(item));
        if (dto.CanReport)
        {
            dto.Episodes = item is Season s ? EpisodesOf(s).Count : null;
            dto.ReportedBefore = IsRefused(data, key, item, user.Id);
            dto.ReportsFull = !admin && Settings.MostOpenReports is > 0 and var most && Started(data, user.Id) >= most ? most : null;
        }
    }

    /// <summary>A user reports a copy. Is there a report already, theirs joins it.</summary>
    public Outcome Report(User user, bool admin, Guid itemId, Reason reason, string? note, bool leaving)
    {
        if (!Settings.Reports || library.GetItemById<BaseItem>(itemId, user) is not { } item || item is not (Movie or Season or Episode) || item.IsVirtualItem || !arr.IsSetUp(AppOf(item)))
        {
            return Outcome.NotFound;
        }

        if (leaving || (reason == Reason.ThreeD && item is not Movie))
        {
            return Outcome.NotAllowed;
        }

        var key = KeyOf(item);
        var most = admin ? 0 : Settings.MostOpenReports;
        var words = string.Concat((note ?? string.Empty).Trim().Take(MostNote).Select(c => char.IsControl(c) ? ' ' : c));
        Report? made = null;
        var outcome = store.Change(data =>
        {
            // The whole season is reported already, or this copy was, and it stays.
            if ((item is Episode { Season: { } season } && data.Open.ContainsKey(KeyOf(season))) || IsRefused(data, key, item, user.Id))
            {
                return Outcome.NotAllowed;
            }

            if (!data.Open.TryGetValue(key, out var report))
            {
                if (most > 0 && Started(data, user.Id) >= most)
                {
                    return Outcome.TooMany;
                }

                data.Open[key] = report = made = new Report { Id = Guid.NewGuid(), ItemId = item.Id, Name = NameOf(item), Year = YearOf(item), Type = item.GetBaseItemKind().ToString(), Reason = reason, At = DateTimeOffset.UtcNow, StartedBy = user.Id };
            }
            else if (report.Stage != Stage.Open)
            {
                return Outcome.NotAllowed;
            }

            report.Users[user.Id] = words;
            if (data.Ended.TryGetValue(key, out var old))
            {
                old.Users.Remove(user.Id);
            }

            return Outcome.Done;
        });
        if (made is not null && outcome == Outcome.Done)
        {
            lookout.Reported(made);
            AskLater(key, made.Id);
        }

        return outcome;
    }

    /// <summary>"Same here", on a report that is open.</summary>
    public Outcome Join(User user, Guid id) => CanSee(user, id) ? store.Change(data =>
    {
        if (Find(data, id) is not { Report.Stage: Stage.Open } found)
        {
            return Outcome.NotFound;
        }

        found.Report.Users.TryAdd(user.Id, string.Empty);
        return Outcome.Done;
    }) : Outcome.NotFound;

    /// <summary>Takes a user's own report back. When nobody's is left, the whole report is gone.</summary>
    public Outcome TakeBack(User user, Guid id) => store.Change(data =>
    {
        if (Find(data, id) is { Report.Stage: Stage.Open } found && found.Report.Work is null && found.Report.Users.Remove(user.Id))
        {
            if (found.Report.StartedBy == user.Id)
            {
                found.Report.StartedBy = null;
            }

            if (found.Report.Users.Count == 0)
            {
                data.Open.Remove(found.Key);
            }
        }

        return Outcome.Done;
    });

    /// <summary>This user has seen how their reports ended.</summary>
    public void Seen(User user)
    {
        if (store.Read().Ended.Values.Any(e => e.Users.Contains(user.Id) && !e.Seen.Contains(user.Id)))
        {
            store.Change(data => data.Ended.Values.Count(e => e.Users.Contains(user.Id) && e.Seen.Add(user.Id)));
        }
    }

    // ---------- what an admin does ----------

    /// <summary>Asks which other copies there are. It goes on when this takes too long for one request, and the next one gets the answer.</summary>
    public async Task<Outcome> CheckAsync(Guid id)
    {
        var check = _checks.GetOrAdd(id, i => Task.Run(() => LookForOthersAsync(i)));
        if (await Task.WhenAny(check, Task.Delay(_pressed)).ConfigureAwait(false) != check)
        {
            return Outcome.Working;
        }

        _checks.TryRemove(id, out _);
        return await check.ConfigureAwait(false);
    }

    /// <summary>
    /// Replaces a copy. First it is made sure which file it is and where it came from. Then the file goes, and only when it is really gone the release is blocked and a new one searched for.
    /// </summary>
    public async Task<Outcome> ReplaceAsync(Guid id)
    {
        await _one.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Find(store.Read(), id) is not { Report.Stage: Stage.Open } found || found.Report.Work is not null)
            {
                return Outcome.NotFound;
            }

            var (key, report) = found;
            if (library.GetItemById(report.ItemId) is not { } item)
            {
                return Outcome.NotKnown;
            }

            var copy = await LocateAsync(item).ConfigureAwait(false);
            if (copy is null)
            {
                return Outcome.NotTaken;                             // the app can't be asked, so nothing is touched
            }

            var shown = report.Copy;
            if (shown is null || !shown.IsSameAs(copy))
            {
                store.Change(data => Find(data, id) is { } now ? now.Report.Copy = copy : null);
                return copy.Known ? Outcome.Changed : Outcome.NotKnown;
            }

            if (!copy.Known)
            {
                return Outcome.NotKnown;
            }

            var app = AppOf(report.Type);
            var files = copy.Files.ConvertAll(f => f.Id);
            var seers = users.GetUsers().Where(u => library.GetItemById<BaseItem>(item.Id, u) is not null).Select(u => u.Id).ToHashSet();
            store.Change(data =>
            {
                var now = Find(data, id)!.Value.Report;
                now.Work = new Work { Files = files, Since = DateTimeOffset.UtcNow };
                now.Seers = seers;
                return true;
            });

            var said = await arr.DeleteAsync(app, files).ConfigureAwait(false);
            var outcome = await SettleAsync(key, id, said).ConfigureAwait(false);
            if (outcome == Outcome.Done)
            {
                logger.LogInformation("A reported copy of {Name} was deleted and is being replaced.", report.Name);
                Ring();                                              // the rest goes on by itself
            }

            return outcome;
        }
        finally
        {
            _one.Release();
        }
    }

    /// <summary>The admin has repaired it some other way, or says that nothing is wrong with it.</summary>
    public Outcome Close(Guid? me, Guid id, Ending ending)
    {
        LogLine? line = null;
        var outcome = store.Change(data =>
        {
            var stage = ending == Ending.Closed ? Stage.NotFound : Stage.Open;
            if (Find(data, id) is not { } found || found.Report.Stage != stage || (stage == Stage.Open && found.Report.Work is not null))
            {
                return Outcome.NotFound;
            }

            var (key, report) = found;
            if (ending == Ending.Declined && library.GetItemById(report.ItemId) is { } item)
            {
                var file = FileOf(item);
                if (!data.Refused.TryGetValue(key, out var refusal) || refusal.File != file)
                {
                    data.Refused[key] = refusal = new Refusal { File = file };
                }

                refusal.Users.UnionWith(report.Users.Keys);
            }

            line = End(data, key, report, ending, me);
            return Outcome.Done;
        });
        if (line is not null)
        {
            history.Write(line);
        }

        return outcome;
    }

    /// <summary>Searches once more, after a day without a new copy.</summary>
    public async Task<Outcome> SearchAgainAsync(Guid id)
    {
        await _one.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Find(store.Read(), id) is not { Report: { Stage: Stage.NotFound, Work: not null, Copy: not null } report })
            {
                return Outcome.NotFound;
            }

            if (!await arr.SearchAsync(AppOf(report.Type), report.Copy.Title, report.Copy.Season, report.Work.Episodes).ConfigureAwait(false))
            {
                return Outcome.NotTaken;
            }

            store.Change(data =>
            {
                var now = Find(data, id)!.Value.Report;
                now.Stage = Stage.Replacing;
                now.Work!.Since = DateTimeOffset.UtcNow;
                return true;
            });
            return Outcome.Done;
        }
        finally
        {
            _one.Release();
        }
    }

    // ---------- what goes on by itself ----------

    /// <summary>Goes on with every replacement: the steps that are left, and has the new copy come?</summary>
    public async Task WatchAsync()
    {
        foreach (var (key, report) in store.Read().Open.Where(r => r.Value.Work is not null).ToList())
        {
            await _one.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!store.Read().Open.TryGetValue(key, out var now) || now.Id != report.Id || now.Work is null)
                {
                    continue;
                }

                if (now.Stage == Stage.Open && await SettleAsync(key, now.Id, false).ConfigureAwait(false) != Outcome.Done)
                {
                    continue;                                        // Jellyfin stopped while the file was being deleted, and it is still there
                }

                await GoOnAsync(key).ConfigureAwait(false);
            }
            finally
            {
                _one.Release();
            }
        }
    }

    public override void Dispose()
    {
        _one.Dispose();
        _bell.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var wait = TimeSpan.FromSeconds(30);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _bell.WaitAsync(wait, stoppingToken).ConfigureAwait(false);
                await WatchAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Last Call's look at the replacements failed. It tries again later.");
            }

            wait = TimeSpan.FromMinutes(2);
        }
    }

    private void Ring()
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

    // What is really gone? An answer can get lost, so the app's own list of files settles it.
    private async Task<Outcome> SettleAsync(string key, Guid id, bool said)
    {
        var report = store.Read().Open[key];
        var (copy, work) = (report.Copy!, report.Work!);
        var left = await arr.FilesAsync(AppOf(report.Type), copy.Title).ConfigureAwait(false);
        if (!left.Ok && !said)
        {
            return Outcome.NotTaken;                                 // not known. The next look finds out
        }

        var there = left.Ok ? left.Value!.Select(f => f.Id).ToHashSet() : [];
        var gone = work.Files.Where(f => !there.Contains(f)).ToList();
        return store.Change(data =>
        {
            var now = data.Open[key];
            if (gone.Count == 0)
            {
                now.Work = null;                                     // refused, and nothing has changed
                return Outcome.NotTaken;
            }

            var went = now.Copy!.Files.Where(f => gone.Contains(f.Id)).ToList();
            now.Work!.Gone = gone;
            now.Work.Block = went.Where(f => f.Grab is not null).Select(f => f.Grab!.Value).Distinct().ToList();
            now.Work.Episodes = went.SelectMany(f => f.Episodes).Distinct().ToList();
            now.Work.Missing = now.Work.Episodes.Count;
            now.Work.Since = DateTimeOffset.UtcNow;
            now.Stage = Stage.Replacing;
            return Outcome.Done;
        });
    }

    private async Task GoOnAsync(string key)
    {
        var report = store.Read().Open[key];
        var (app, copy, work) = (AppOf(report.Type), report.Copy!, report.Work!);
        var own = report.Type == nameof(BaseItemKind.Season) ? copy.Season : null;
        if (report.Stage == Stage.Replacing && DateTimeOffset.UtcNow - work.Since > _patience)
        {
            store.Change(data => data.Open.TryGetValue(key, out var late) && late.Id == report.Id ? late.Stage = Stage.NotFound : Stage.NotFound);
        }

        if (!work.Searched)
        {
            if (work.Mark is null)
            {
                if (await arr.CommandsAsync(app).ConfigureAwait(false) is not { Ok: true } before)
                {
                    return;
                }

                Note(w => w.Mark = before.Value!.Select(c => c.Id).DefaultIfEmpty(0).Max());
            }

            // Both apps can be set to stop monitoring a title when its file is deleted. This comes before the block, because a blocked download can start
            // the app's own search at once, and that one skips what isn't monitored without a word.
            if (!work.Monitored)
            {
                if (!await arr.MonitorAsync(app, copy.Title, work.Episodes).ConfigureAwait(false))
                {
                    return;
                }

                Note(w => w.Monitored = true);
            }

            foreach (var grab in work.Block.Except(work.Blocked))
            {
                if (await arr.FailAsync(app, grab).ConfigureAwait(false))
                {
                    Note(w => w.Blocked.Add(grab));
                }
                else if (DateTimeOffset.UtcNow - work.Since < _blocking)
                {
                    return;                                          // it is tried again, but not for ever, because meanwhile nobody can watch it
                }
            }

            // After a blocked download the app may search by itself. Two searches could fetch two copies, so it is only told to when it doesn't.
            if (!await SearchesAlreadyAsync(app, copy.Title, own, work).ConfigureAwait(false) && !await arr.SearchAsync(app, copy.Title, own, work.Episodes).ConfigureAwait(false))
            {
                return;
            }

            Note(w => w.Searched = true);
        }

        var missing = await MissingAsync(app, copy, work).ConfigureAwait(false);
        if (missing is null)
        {
            return;
        }

        LogLine? line = null;
        store.Change(data =>
        {
            if (!data.Open.TryGetValue(key, out var now) || now.Id != report.Id)
            {
                return false;                                        // an admin closed it at this moment
            }

            now.Work!.Missing = missing.Value;
            if (missing > 0)
            {
                return true;
            }

            data.Replaced[key] = DateTimeOffset.UtcNow;
            line = End(data, key, now, Ending.Replaced, null);
            return true;
        });
        if (line is not null)
        {
            history.Write(line);
            lookout.Replaced(report);
            logger.LogInformation("There is a new copy of {Name}.", report.Name);
        }

        return;

        void Note(Action<Work> change)
        {
            work = store.Change(data =>
            {
                var steps = data.Open.TryGetValue(key, out var now) && now.Id == report.Id ? now.Work! : work;
                change(steps);
                return steps;
            });
        }
    }

    private async Task<bool> SearchesAlreadyAsync(App app, int title, int? season, Work work)
    {
        if (work.Blocked.Count == 0 || !await arr.SearchesByItselfAsync(app).ConfigureAwait(false))
        {
            return false;
        }

        for (var until = DateTimeOffset.UtcNow + OwnSearch; ;)
        {
            var commands = (await arr.CommandsAsync(app).ConfigureAwait(false)).Value?.Where(c => c.Id > work.Mark && c.Body is not null).ToList() ?? [];
            if (app == App.Radarr ? commands.Any(c => c.Name == "MoviesSearch" && c.Body!.MovieIds?.Contains(title) == true)
                : (season is not null && commands.Any(c => c.Name == "SeasonSearch" && c.Body!.SeriesId == title && c.Body.SeasonNumber == season))
                  || !work.Episodes.Except(commands.Where(c => c.Name == "EpisodeSearch").SelectMany(c => c.Body!.EpisodeIds ?? [])).Any())
            {
                return true;
            }

            if (DateTimeOffset.UtcNow >= until)
            {
                return false;
            }

            await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        }
    }

    // How many still have no new file. Nothing (null) when the app can't be asked.
    private async Task<int?> MissingAsync(App app, Copy copy, Work work)
    {
        if (app == App.Radarr)
        {
            var files = await arr.FilesAsync(app, copy.Title).ConfigureAwait(false);
            return files.Ok ? files.Value!.Any(f => !work.Files.Contains(f.Id)) ? 0 : 1 : null;
        }

        var episodes = await arr.EpisodesAsync(copy.Title, copy.Season ?? 0).ConfigureAwait(false);
        return episodes.Ok ? work.Episodes.Count(e => !episodes.Value!.Any(x => x.Id == e && x.EpisodeFileId > 0 && !work.Gone.Contains(x.EpisodeFileId))) : null;
    }

    // ---------- finding the file ----------

    private void AskLater(string key, Guid id)
    {
        if (_asked.TryGetValue(id, out var last) && last > DateTimeOffset.UtcNow.AddSeconds(-20))
        {
            return;
        }

        _asked[id] = DateTimeOffset.UtcNow;
        _ = Task.Run(async () =>
        {
            try
            {
                if (store.Read().Open.TryGetValue(key, out var report) && library.GetItemById(report.ItemId) is { } item && await LocateAsync(item).ConfigureAwait(false) is { } copy)
                {
                    store.Change(data => data.Open.TryGetValue(key, out var now) && now.Id == id && now.Copy is not { Known: true } && now.Work is null ? now.Copy = copy : null);
                }
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "The file of a reported title could not be looked up.");
            }
        });
    }

    private async Task<Outcome> LookForOthersAsync(Guid id)
    {
        if (Find(store.Read(), id) is not { Report.Stage: Stage.Open } found || library.GetItemById(found.Report.ItemId) is not { } item)
        {
            return Outcome.NotFound;
        }

        if ((found.Report.Copy ?? await LocateAsync(item).ConfigureAwait(false)) is not { } copy)
        {
            return Outcome.NotTaken;
        }

        if (!copy.Known)
        {
            return Outcome.NotKnown;
        }

        var season = found.Report.Type == nameof(BaseItemKind.Season) ? copy.Season : null;
        var answer = await arr.ReleasesAsync(AppOf(found.Report.Type), copy.Title, season, copy.Files[0].Episodes.FirstOrDefault()).ConfigureAwait(false);
        if (!answer.Ok)
        {
            return Outcome.NotTaken;
        }

        var ours = copy.Files.Select(f => f.Release).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var others = answer.Value!.Where(r => r.Title is { Length: > 0 } title && !ours.Contains(title) && r.IsUsable).DistinctBy(r => r.Title, StringComparer.OrdinalIgnoreCase).ToList();
        store.Change(data => Find(data, id) is { } now ? now.Report.Found = new Found { All = others.Count, ThreeD = others.Count(r => r.IsThreeD) } : null);
        return Outcome.Done;
    }

    // Which file is it, in Radarr or Sonarr, and from which download? The title is matched by its number and never by its name,
    // and the file has to be the very one that Jellyfin plays. Nothing (null) when the app can't be asked.
    private async Task<Copy?> LocateAsync(BaseItem item)
    {
        var unknown = new Copy();
        var names = NamesOf(item);
        if (item is Movie)
        {
            if (Number(item, MetadataProvider.Tmdb) is not { } tmdb)
            {
                return unknown;
            }

            var movies = await arr.MoviesAsync(tmdb).ConfigureAwait(false);
            if (!movies.Ok)
            {
                return null;
            }

            if (movies.Value!.Where(m => m.TmdbId == tmdb).ToList() is not [var movie])
            {
                return unknown;
            }

            var files = await arr.FilesAsync(App.Radarr, movie.Id).ConfigureAwait(false);
            var lines = await arr.HistoryAsync(App.Radarr, movie.Id, null).ConfigureAwait(false);
            if (!files.Ok || !lines.Ok)
            {
                return null;
            }

            var ours = files.Value!.Where(f => names.Contains(f.Name)).ToList();
            return ours.Count == 0 ? unknown : new Copy { Known = true, Title = movie.Id, Files = ours.ConvertAll(f => From(f, lines.Value!, [])) };
        }

        var series = item switch { Season s => s.Series, Episode e => e.Series, _ => null };
        var number = item is Season ? item.IndexNumber : item.ParentIndexNumber;
        if (series is null || number is null || Number(series, MetadataProvider.Tvdb) is not { } tvdb)
        {
            return unknown;
        }

        var shows = await arr.SeriesAsync(tvdb).ConfigureAwait(false);
        if (!shows.Ok)
        {
            return null;
        }

        if (shows.Value!.Where(s => s.TvdbId == tvdb).ToList() is not [var show])
        {
            return unknown;
        }

        var episodes = await arr.EpisodesAsync(show.Id, number.Value).ConfigureAwait(false);
        var all = await arr.FilesAsync(App.Sonarr, show.Id).ConfigureAwait(false);
        var log = await arr.HistoryAsync(App.Sonarr, show.Id, number).ConfigureAwait(false);
        if (!episodes.Ok || !all.Ok || !log.Ok)
        {
            return null;
        }

        List<CopyFile> found = [];
        foreach (var file in all.Value!.Where(f => names.Contains(f.Name)))
        {
            var inside = episodes.Value!.Where(e => e.EpisodeFileId == file.Id && e.SeasonNumber == number).ToList();
            if (inside.Count > 0 && (item is Season || inside.Any(e => e.EpisodeNumber == item.IndexNumber)))
            {
                found.Add(From(file, log.Value!, inside));
            }
        }

        return found.Count == 0 ? unknown : new Copy { Known = true, Title = show.Id, Season = number, Files = found };
    }

    private static CopyFile From(FileDto file, List<EventDto> lines, List<EpisodeDto> episodes)
    {
        // The import says which file it made and from which download. A tool can have given the file another ending since, so its name counts too.
        var number = file.Id.ToString(CultureInfo.InvariantCulture);
        var imports = lines.Where(l => l.Is("downloadFolderImported") && !string.IsNullOrEmpty(l.DownloadId)).OrderByDescending(l => l.Date).ToList();
        var import = imports.FirstOrDefault(l => l.Get("fileId") == number)
            ?? imports.FirstOrDefault(l => l.Get("importedPath") is { } path && FileDto.StemOf(path) == FileDto.StemOf(file.Name));
        var grab = import is null ? null : lines.Where(l => l.Is("grabbed") && string.Equals(l.DownloadId, import.DownloadId, StringComparison.OrdinalIgnoreCase)).MaxBy(l => l.Date);
        return new CopyFile
        {
            Id = file.Id,
            Name = file.Name,
            Size = file.Size,
            Quality = file.Quality?.Quality?.Name,
            Grab = grab?.Id,
            Release = new[] { grab?.SourceTitle, import?.SourceTitle, file.SceneName, file.Name }.First(n => !string.IsNullOrEmpty(n))!,
            Episodes = episodes.ConvertAll(e => e.Id),
            Numbers = episodes.Select(e => e.EpisodeNumber).Order().ToList()
        };
    }

    // The names of all its files. A movie or an episode can have more than one version.
    private HashSet<string> NamesOf(BaseItem item) => (item is Season season ? EpisodesOf(season) : [item])
        .SelectMany(i => i is Video video ? video.GetAllVersions().Select(v => v.Path) : [i.Path])
        .Select(FileDto.NameOf).Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);

    private List<BaseItem> EpisodesOf(Season season) => library.GetItemList(new InternalItemsQuery
    {
        AncestorIds = [season.SeriesId],
        IncludeItemTypes = [BaseItemKind.Episode],
        IsVirtualItem = false,
        Recursive = true,
        DtoOptions = new DtoOptions(false) { EnableImages = false }
    }).Where(e => e is Episode episode && episode.SeasonId == season.Id).ToList();

    // ---------- small things ----------

    private static App AppOf(BaseItem item) => item is Movie ? App.Radarr : App.Sonarr;

    private static App AppOf(string type) => type == nameof(BaseItemKind.Movie) ? App.Radarr : App.Sonarr;

    private static int? Number(BaseItem item, MetadataProvider provider) => int.TryParse(item.GetProviderId(provider), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : null;

    private static string KeyOf(BaseItem item)
    {
        var tvdb = item switch { Season { Series: { } show } => Number(show, MetadataProvider.Tvdb), Episode { Series: { } show } => Number(show, MetadataProvider.Tvdb), _ => null };
        return item switch
        {
            Movie when Number(item, MetadataProvider.Tmdb) is { } tmdb => FormattableString.Invariant($"movie:{tmdb}"),
            Season when tvdb is not null && item.IndexNumber is { } season => FormattableString.Invariant($"season:{tvdb}:{season}"),
            Episode when tvdb is not null && item.ParentIndexNumber is { } season && item.IndexNumber is { } episode => FormattableString.Invariant($"episode:{tvdb}:{season}:{episode}"),
            _ => "item:" + item.Id.ToString("N")
        };
    }

    private static string NameOf(BaseItem item) => item is Episode { Series: { } show, ParentIndexNumber: { } season, IndexNumber: { } number }
        ? FormattableString.Invariant($"{show.Name} · S{season}:E{number} · {item.Name}")
        : HistoryStore.NameOf(item);

    private static int? YearOf(BaseItem item) => item.ProductionYear ?? item switch { Season s => s.Series?.ProductionYear, Episode e => e.Series?.ProductionYear, _ => null };

    private static (string Key, Report Report)? Find(ReportData data, Guid id) => data.Open.FirstOrDefault(r => r.Value.Id == id) is { Value: { } report } found ? (found.Key, report) : null;

    private static int Started(ReportData data, Guid user) => data.Open.Values.Count(r => r.StartedBy == user && r.Stage == Stage.Open);

    // The copy is known by the name of its file. For a season, by all of them together.
    private string FileOf(BaseItem item) => string.Join('\n', NamesOf(item).Order(StringComparer.Ordinal));

    private bool IsRefused(ReportData data, string key, BaseItem item, Guid user) => data.Refused.TryGetValue(key, out var refusal) && refusal.Users.Contains(user) && refusal.File == FileOf(item);

    // Closes a report and tells everyone who made it. Returns the line for the history.
    private static LogLine End(ReportData data, string key, Report report, Ending ending, Guid? me)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var old in data.Ended.Where(e => e.Value.At + _news <= now).Select(e => e.Key).ToList())
        {
            data.Ended.Remove(old);
        }

        data.Open.Remove(key);
        var who = report.Users.Keys.Where(u => u != me).ToHashSet();
        if (who.Count > 0)
        {
            data.Ended[key] = new Ended { Id = report.Id, ItemId = report.ItemId, Name = report.Name, Year = report.Year, Type = report.Type, Ending = ending, At = now, Users = who };
        }

        // With a new season, what was said about single episodes of the old one is over too.
        if (ending == Ending.Replaced && key.StartsWith("season:", StringComparison.Ordinal))
        {
            foreach (var (other, episode) in data.Open.Where(o => o.Key.StartsWith("episode:" + key["season:".Length..] + ":", StringComparison.Ordinal) && o.Value.Work is null).ToList())
            {
                End(data, other, episode, Ending.Replaced, null);
            }
        }

        return new LogLine
        {
            At = now,
            What = ending switch { Ending.Replaced => Happening.Replaced, Ending.Fixed => Happening.Fixed, Ending.Declined => Happening.ReportDeclined, _ => Happening.ReportClosed },
            Name = report.Name,
            Year = report.Year,
            Type = report.Type,
            Reason = report.Reason.ToString()
        };
    }

    private static void Describe(ProblemDto dto, string key, Report report, ReportData data, HashSet<Guid> known)
    {
        dto.Count = Math.Max(1, report.Users.Keys.Count(known.Contains));
        dto.Notes.AddRange(report.Users.Values.Where(n => n.Length > 0).Take(5));
        dto.Again = data.Replaced.ContainsKey(key);
        dto.Others = report.Found is { } found ? new OthersDto { All = found.All, ThreeD = found.ThreeD } : null;
        if (report.Work is { } work && report.Stage != Stage.Open)
        {
            dto.Hours = (int)(DateTimeOffset.UtcNow - work.Since).TotalHours;
            dto.Missing = work.Missing;
            dto.Stuck = work.Files.Count - work.Gone.Count;
            dto.Episodes = work.Episodes.Count;
        }

        if (report.Copy is not { } copy)
        {
            return;
        }

        dto.Unknown = !copy.Known;
        if (copy.Files.Count == 0)
        {
            return;
        }

        var releases = copy.Files.Select(f => f.Release).Distinct().ToList();
        dto.Release = releases[0];
        dto.Downloads = releases.Count;
        dto.Quality = copy.Files.Select(f => f.Quality).Distinct().ToList() is [var quality] ? quality : null;
        dto.Size = copy.Files.Sum(f => f.Size);
        dto.ByHand = report.Stage != Stage.Open && report.Work is { Searched: true } done ? done.Blocked.Count == 0 : copy.Files.TrueForAll(f => f.Grab is null);
        dto.PartlyByHand = !dto.ByHand && copy.Files.Exists(f => f.Grab is null);
        if (report.Type == nameof(BaseItemKind.Season))
        {
            dto.Episodes ??= copy.Files.Sum(f => f.Episodes.Count);
        }
        else if (copy.Files.Find(f => f.Numbers.Count > 1) is { } shared)
        {
            dto.Twin.AddRange(shared.Numbers);
        }
    }

    private bool CanSee(User user, Guid id) => Settings.Reports && Find(store.Read(), id) is { } found && library.GetItemById<BaseItem>(found.Report.ItemId, user) is not null;

    // A new file can be a new title for Jellyfin, with the same number.
    private BaseItem? Again(string key, User user)
    {
        var parts = key.Split(':');
        var movie = parts[0] == "movie";
        if (parts[0] == "item")
        {
            return null;
        }

        var found = library.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = [movie ? BaseItemKind.Movie : BaseItemKind.Series],
            HasAnyProviderId = new Dictionary<string, string> { [movie ? "Tmdb" : "Tvdb"] = parts[1] },
            IsVirtualItem = false,
            Recursive = true,
            DtoOptions = new DtoOptions(false)
        }).FirstOrDefault();
        return movie || found is null ? found : library.GetItemList(new InternalItemsQuery(user)
        {
            AncestorIds = [found.Id],
            IncludeItemTypes = [parts[0] == "season" ? BaseItemKind.Season : BaseItemKind.Episode],
            IsVirtualItem = false,
            Recursive = true,
            DtoOptions = new DtoOptions(false)
        }).FirstOrDefault(i => KeyOf(i) == key);
    }

    private void Picture(TitleDto dto, BaseItem? item)
    {
        if (item is null)
        {
            return;
        }

        dto.ItemId = item.Id;
        var pictured = item is Episode { Series: { } show } ? show : item is Season { Series: { } whole } && !item.HasImage(ImageType.Primary, 0) ? whole : item;
        dto.ImageId = pictured.Id;
        if (pictured.GetImageInfo(ImageType.Primary, 0) is { } picture)
        {
            dto.ImageTag = images.GetImageCacheTag(pictured, picture);
        }
    }
}
