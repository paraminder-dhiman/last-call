using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.LastCall.Api;
using Jellyfin.Plugin.LastCall.Configuration;
using Jellyfin.Plugin.LastCall.History;
using Jellyfin.Plugin.LastCall.Maintainerr;
using Jellyfin.Plugin.LastCall.Reports;
using Jellyfin.Plugin.LastCall.Votes;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall;

/// <summary>How a request ended. The page only needs to know whether it worked, and an admin why not.</summary>
public enum Outcome
{
    Done,
    NotFound,
    NotAllowed,
    TooMany,
    NoList,
    NotTaken,

    /// <summary>The file isn't the one that was shown any more.</summary>
    Changed,

    /// <summary>Radarr or Sonarr doesn't have this title with this file.</summary>
    NotKnown,

    /// <summary>It takes longer. The same question again gets the answer.</summary>
    Working
}

/// <summary>
/// The rules of the plugin: what a user sees, who may ask, who may vote, and what an admin's word does.
/// </summary>
public sealed class LastCallService(
    MaintainerrClient maintainerr,
    VoteStore store,
    SizeBook sizes,
    HistoryStore history,
    Lookout lookout,
    ReportService reports,
    Unfinished unfinished,
    ILibraryManager library,
    IUserManager users,
    IUserDataManager userData,
    IImageProcessor images,
    ILogger<LastCallService> logger) : IDisposable
{
    private static readonly TimeSpan _news = TimeSpan.FromDays(7);           // how long the outcome of an ask is shown
    private readonly SemaphoreSlim _deciding = new(1, 1);
    private readonly ConcurrentDictionary<Guid, (DateTimeOffset Until, int Count)> _seasons = [];

    private static PluginConfiguration Settings => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <summary>All that the home page, the window and the icon need. Only titles this user may see.</summary>
    public async Task<StateDto> GetStateAsync(User user, bool admin, CancellationToken cancellationToken)
    {
        var data = store.Read();
        var state = new StateDto { Admin = admin, Row = !data.RowOff.Contains(user.Id) };
        reports.Fill(state, user, admin);                            // these don't need Maintainerr
        if (!MaintainerrClient.IsSetUp)
        {
            return state;
        }

        var answer = await maintainerr.GetListsAsync(false, cancellationToken).ConfigureAwait(false);
        var leaving = Leaving(answer);
        var everyone = users.GetUsers().ToList();
        var known = everyone.Select(u => u.Id).ToHashSet();
        foreach (var (id, entry) in leaving.OrderBy(l => l.Value.LeavesAt ?? DateTimeOffset.MaxValue).ThenBy(l => l.Value.AddedAt))
        {
            if (library.GetItemById<BaseItem>(id, user) is { } item)
            {
                var dto = Describe<LeavingDto>(item);
                When(item, entry, user, data, known, dto);
                dto.Undo = admin && data.Approved.ContainsKey(id);
                state.Leaving.Add(dto);
            }
        }

        // What you have started comes first. The rest keeps its order.
        var ordered = state.Leaving.OrderByDescending(l => l.Unfinished).ToList();
        state.Leaving.Clear();
        state.Leaving.AddRange(ordered);

        List<(BaseItem Item, OpenVote Vote)> open = [];
        foreach (var (id, vote) in data.Open.OrderBy(v => v.Value.AskedAt))
        {
            if (!leaving.ContainsKey(id) && library.GetItemById<BaseItem>(id, user) is { } item)
            {
                open.Add((item, vote));
            }
        }

        var favorites = Favorites(open.ConvertAll(o => o.Item), everyone);
        foreach (var (item, vote) in open)
        {
            var dto = Describe<VoteDto>(item);
            dto.Seasons = Seasons(item);
            Count(vote, user.Id, known, favorites.Contains(item.Id), dto);
            state.Votes.Add(dto);
        }

        foreach (var (id, decision) in data.Decided.Where(d => d.Value.Users.Contains(user.Id) && d.Value.At + _news > DateTimeOffset.UtcNow && !data.Open.ContainsKey(d.Key)).OrderByDescending(d => d.Value.At))
        {
            // "It leaves" is only said while that is so. Not when it came off the list some other way, and not when Maintainerr can't say.
            if ((decision.Verdict is Verdict.Declined or Verdict.Kept || leaving.ContainsKey(id)) && library.GetItemById<BaseItem>(id, user) is { } item)
            {
                var dto = Describe<DecidedDto>(item);
                dto.Verdict = decision.Verdict.ToString();
                dto.New = !decision.Seen.Contains(user.Id);
                if (leaving.TryGetValue(id, out var entry))
                {
                    dto.Days = DaysLeft(entry);
                    dto.Date = entry.LeavesAt?.UtcDateTime;
                }

                state.Decided.Add(dto);
            }
        }

        if (admin)
        {
            foreach (var (id, _) in data.Kept.Where(k => k.Value.Done && !leaving.ContainsKey(k.Key)).OrderByDescending(k => k.Value.At))
            {
                if (library.GetItemById<BaseItem>(id, user) is { } item)
                {
                    state.Kept.Add(Describe<TitleDto>(item));
                }
            }
        }

        return state;
    }

    /// <summary>What each title in the admin's window takes on disk. Asked for on its own, so the window never waits for it.</summary>
    /// <remarks>Jellyfin writes an id without dashes, but not when it is a key. So the keys are written out here, or the page couldn't match them with its titles.</remarks>
    public async Task<Dictionary<string, long>> GetSizesAsync(User user, CancellationToken cancellationToken)
    {
        var state = await GetStateAsync(user, true, cancellationToken).ConfigureAwait(false);
        var found = await sizes.GetAsync([.. state.Leaving.Select(t => t.Id), .. state.Votes.Select(t => t.Id)], cancellationToken).ConfigureAwait(false);
        return found.ToDictionary(s => s.Key.ToString("N"), s => s.Value);
    }

    /// <summary>What the page of one title needs. Empty when this user may not see it.</summary>
    public async Task<ItemDto?> GetItemAsync(User user, bool admin, Guid id, CancellationToken cancellationToken)
    {
        if (library.GetItemById<BaseItem>(id, user) is not { } item)
        {
            return null;
        }

        var dto = new ItemDto { Name = item.Name, Type = item.GetBaseItemKind().ToString() };
        var leaving = MaintainerrClient.IsSetUp ? Leaving(await maintainerr.GetListsAsync(false, cancellationToken).ConfigureAwait(false)) : [];
        reports.Fill(dto, user, admin, item, IsLeaving(item, leaving));
        if (!MaintainerrClient.IsSetUp)
        {
            return dto;
        }

        var everyone = users.GetUsers().ToList();
        if (leaving.TryGetValue(id, out var entry))
        {
            dto.Leaving = new WhenDto();
            When(item, entry, user, store.Read(), everyone.Select(u => u.Id).ToHashSet(), dto.Leaving);
            return dto;
        }

        if (!CanBeVotedOn(item))
        {
            return dto;
        }

        dto.Seasons = Seasons(item);
        dto.Favorite = Favorites([item], everyone).Contains(id);
        if (store.Read().Open.TryGetValue(id, out var vote))
        {
            dto.Vote = new TallyDto();
            Count(vote, user.Id, everyone.Select(u => u.Id).ToHashSet(), dto.Favorite, dto.Vote);
        }
        else
        {
            dto.CanAsk = Watched(user, item) && !StillWaiting(id);
            dto.AsksFull = dto.CanAsk && !admin && Settings.MostOpenAsks is > 0 and var most && OpenAsks(user, leaving) >= most ? most : null;
        }

        return dto;
    }

    /// <summary>
    /// Votes on a title. The first vote on a title is the ask itself, and that one needs more: the user has watched it, or any one episode of a show, and it wasn't declined a short while ago.
    /// </summary>
    public async Task<Outcome> VoteAsync(User user, bool admin, Guid id, bool remove, CancellationToken cancellationToken)
    {
        if (!MaintainerrClient.IsSetUp || library.GetItemById<BaseItem>(id, user) is not { } item || !CanBeVotedOn(item))
        {
            return Outcome.NotFound;
        }

        var leaving = Leaving(await maintainerr.GetListsAsync(false, cancellationToken).ConfigureAwait(false));
        if (leaving.ContainsKey(id) || Favorites([item], users.GetUsers().ToList()).Contains(id))
        {
            return Outcome.NotAllowed;
        }

        var mayAsk = remove && Watched(user, item) && !StillWaiting(id);
        var most = admin ? 0 : Settings.MostOpenAsks;
        var asked = false;
        var outcome = store.Change(data =>
        {
            if (!data.Open.TryGetValue(id, out var vote))
            {
                if (!mayAsk)
                {
                    return Outcome.NotAllowed;
                }

                // Counted in here, where only one change happens at a time, so ten asks at the same moment don't get past it.
                if (most > 0 && OpenAsks(user, leaving, data) >= most)
                {
                    return Outcome.TooMany;
                }

                data.Open[id] = vote = new OpenVote { AskedAt = DateTimeOffset.UtcNow, AskedBy = user.Id };
                data.Declined.Remove(id);
                asked = true;
            }

            vote.Votes[user.Id] = remove;
            return Outcome.Done;
        });
        if (asked)
        {
            lookout.Asked(item);
        }

        return outcome;
    }

    /// <summary>Takes back a user's own vote. When nobody's vote is left, the question is gone too.</summary>
    public Outcome TakeBack(User user, Guid id) => store.Change(data =>
    {
        if (data.Open.TryGetValue(id, out var vote) && vote.Votes.Remove(user.Id))
        {
            if (vote.AskedBy == user.Id)
            {
                vote.AskedBy = null;                                 // others may go on voting, but it is no longer this user's ask
            }

            if (vote.Votes.Count == 0)
            {
                data.Open.Remove(id);
            }
        }

        return Outcome.Done;
    });

    /// <summary>Reports a problem with a copy. Not for one that is leaving anyway.</summary>
    public async Task<Outcome> ReportAsync(User user, bool admin, Guid id, Reason reason, string? note, CancellationToken cancellationToken)
    {
        if (library.GetItemById<BaseItem>(id, user) is not { } item)
        {
            return Outcome.NotFound;
        }

        var leaving = MaintainerrClient.IsSetUp ? Leaving(await maintainerr.GetListsAsync(false, cancellationToken).ConfigureAwait(false)) : [];
        return reports.Report(user, admin, id, reason, note, IsLeaving(item, leaving));
    }

    /// <summary>This user has seen what came of their asks and votes, so the dot goes.</summary>
    public void Seen(User user)
    {
        if (store.Read().Decided.Values.Any(d => d.Users.Contains(user.Id) && !d.Seen.Contains(user.Id)))
        {
            store.Change(data => data.Decided.Values.Count(d => d.Users.Contains(user.Id) && d.Seen.Add(user.Id)));
        }
    }

    /// <summary>The home row or the icon, for one user.</summary>
    public void SetRow(User user, bool on) => store.Change(data => on ? data.RowOff.Remove(user.Id) : data.RowOff.Add(user.Id));

    /// <summary>
    /// The admin says yes. The vote closes only once the title is really on the list, so a Maintainerr that is down loses nothing.
    /// </summary>
    public async Task<Outcome> ApproveAsync(Guid? me, Guid id, CancellationToken cancellationToken)
    {
        await _deciding.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!store.Read().Open.ContainsKey(id) || library.GetItemById(id) is not { } item)
            {
                return Outcome.NotFound;
            }

            if (Favorites([item], users.GetUsers().ToList()).Contains(id))
            {
                return Outcome.NotAllowed;
            }

            var answer = await maintainerr.GetListsAsync(true, CancellationToken.None).ConfigureAwait(false);
            if (!answer.Ok)
            {
                return Outcome.NotTaken;
            }

            if (ListFor(item, answer.Lists) is not { } list)
            {
                logger.LogWarning("There is no Leaving soon list in Maintainerr for the library of {Name}.", item.Name);
                return Outcome.NoList;
            }

            // A title that is being kept is excluded from the rules. That has to go first, or the next run of the rules would take it off the list again.
            var kept = store.Read().Kept.GetValueOrDefault(id);
            if (kept is not null && !await LiftAsync(id, kept).ConfigureAwait(false))
            {
                return Outcome.NotTaken;
            }

            if (!await maintainerr.AddAsync(list, id, Kind(item)).ConfigureAwait(false))
            {
                if (kept is { Done: true })
                {
                    await ExcludeAsync(id, [list], Kind(item), kept.At).ConfigureAwait(false);
                }

                return Outcome.NotTaken;
            }

            store.Change(data =>
            {
                data.Declined.Remove(id);
                data.Wishes.Remove(id);
                data.LetGo.Remove(id);
                data.Approved[id] = new Approval { ListId = list.Id, At = DateTimeOffset.UtcNow };
                Decide(data, id, Verdict.Approved, me, data.Open.GetValueOrDefault(id)?.Votes.Keys);
                return data.Open.Remove(id);
            });
            history.Note(Happening.Approved, item);
            logger.LogInformation("{Name} was approved for removal and is on the list {List}.", item.Name, list.Title);
            return Outcome.Done;
        }
        finally
        {
            _deciding.Release();
        }
    }

    /// <summary>The admin says no. The title stays, and the wait before the next ask begins.</summary>
    public async Task<Outcome> DeclineAsync(Guid? me, Guid id, CancellationToken cancellationToken)
    {
        await _deciding.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var outcome = store.Change(data =>
            {
                if (!data.Open.Remove(id, out var vote))
                {
                    return Outcome.NotFound;
                }

                data.Declined[id] = DateTimeOffset.UtcNow;
                Decide(data, id, Verdict.Declined, me, vote.Votes.Keys);
                return Outcome.Done;
            });
            if (outcome == Outcome.Done && library.GetItemById(id) is { } item)
            {
                history.Note(Happening.Declined, item);
            }

            return outcome;
        }
        finally
        {
            _deciding.Release();
        }
    }

    /// <summary>The admin takes an approval back, and the title comes off the list. Only for titles that a vote put there.</summary>
    public async Task<Outcome> UndoAsync(Guid? me, Guid id, CancellationToken cancellationToken)
    {
        await _deciding.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!store.Read().Approved.TryGetValue(id, out var approval) || library.GetItemById(id) is not { } item)
            {
                return Outcome.NotFound;
            }

            if (!await maintainerr.RemoveAsync(approval.ListId, id, Kind(item)).ConfigureAwait(false))
            {
                return Outcome.NotTaken;
            }

            store.Change(data =>
            {
                Decide(data, id, Verdict.Kept, me, data.Wishes.GetValueOrDefault(id)?.Users);
                data.Wishes.Remove(id);
                data.LetGo.Remove(id);
                return data.Approved.Remove(id);
            });
            history.Note(Happening.Undone, item);
            return Outcome.Done;
        }
        finally
        {
            _deciding.Release();
        }
    }

    /// <summary>A user would like to keep a title that is leaving. Anyone who can see it may say so, once for each stay on the list.</summary>
    public async Task<Outcome> WishAsync(User user, Guid id, CancellationToken cancellationToken)
    {
        if (!MaintainerrClient.IsSetUp || library.GetItemById<BaseItem>(id, user) is null)
        {
            return Outcome.NotFound;
        }

        var leaving = Leaving(await maintainerr.GetListsAsync(false, cancellationToken).ConfigureAwait(false));
        if (!leaving.TryGetValue(id, out var entry))
        {
            return Outcome.NotFound;
        }

        return store.Change(data =>
        {
            if (HasBeenLetGo(data, id, entry))
            {
                return Outcome.NotAllowed;
            }

            // What was said about titles that are off the list again is over.
            foreach (var gone in data.Wishes.Keys.Concat(data.LetGo.Keys).Where(k => !leaving.ContainsKey(k)).ToList())
            {
                data.Wishes.Remove(gone);
                data.LetGo.Remove(gone);
            }

            if (!data.Wishes.TryGetValue(id, out var wish) || wish.Stay != entry.AddedAt)
            {
                data.Wishes[id] = wish = new Wish { Stay = entry.AddedAt };
            }

            wish.Users.Add(user.Id);
            return Outcome.Done;
        });
    }

    /// <summary>Takes a user's own wish back.</summary>
    public Outcome TakeWishBack(User user, Guid id) => store.Change(data =>
    {
        if (data.Wishes.TryGetValue(id, out var wish) && wish.Users.Remove(user.Id) && wish.Users.Count == 0)
        {
            data.Wishes.Remove(id);
        }

        return Outcome.Done;
    });

    /// <summary>
    /// The admin keeps a title: it comes off every Leaving soon list, and the rules of those lists leave it alone from now on.
    /// Without the second part the next run of the rules would put it right back.
    /// </summary>
    public async Task<Outcome> KeepAsync(Guid? me, Guid id, CancellationToken cancellationToken)
    {
        await _deciding.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (library.GetItemById(id) is not { } item)
            {
                return Outcome.NotFound;
            }

            var answer = await maintainerr.GetListsAsync(true, CancellationToken.None).ConfigureAwait(false);
            if (!answer.Ok)
            {
                return Outcome.NotTaken;
            }

            var on = answer.Lists.Where(l => l.Entries.Any(e => e.ItemId == id)).ToList();
            if (on.Count == 0)
            {
                return Outcome.NotFound;
            }

            var kind = Kind(item);
            if (!await ExcludeAsync(id, on, kind, DateTimeOffset.UtcNow).ConfigureAwait(false))
            {
                return Outcome.NotTaken;
            }

            foreach (var list in on)
            {
                if (!await maintainerr.RemoveAsync(list.Id, id, kind).ConfigureAwait(false))
                {
                    // Half of it would be worse than nothing: the title still leaves, but it looks kept.
                    if (store.Read().Kept.TryGetValue(id, out var begun))
                    {
                        await LiftAsync(id, begun).ConfigureAwait(false);
                    }

                    return Outcome.NotTaken;
                }
            }

            store.Change(data =>
            {
                data.Kept[id].Done = true;
                Decide(data, id, Verdict.Kept, me, data.Wishes.GetValueOrDefault(id)?.Users);
                data.Wishes.Remove(id);
                data.LetGo.Remove(id);
                return data.Approved.Remove(id);
            });
            history.Note(Happening.Kept, item);
            logger.LogInformation("{Name} is kept and off the list.", item.Name);
            return Outcome.Done;
        }
        finally
        {
            _deciding.Release();
        }
    }

    /// <summary>The admin lets a title go although someone wanted to keep it. Nobody can ask again until it has been off the list.</summary>
    public async Task<Outcome> LetGoAsync(Guid? me, Guid id, CancellationToken cancellationToken)
    {
        await _deciding.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var answer = await maintainerr.GetListsAsync(false, cancellationToken).ConfigureAwait(false);
            if (!answer.Ok)
            {
                return Outcome.NotTaken;
            }

            if (!Leaving(answer).TryGetValue(id, out var entry))
            {
                return Outcome.NotFound;
            }

            store.Change(data =>
            {
                data.LetGo[id] = entry.AddedAt;
                Decide(data, id, Verdict.LetGo, me, data.Wishes.GetValueOrDefault(id)?.Users);
                return data.Wishes.Remove(id);
            });
            return Outcome.Done;
        }
        finally
        {
            _deciding.Release();
        }
    }

    /// <summary>The rules count for a kept title again. Only what keeping it changed is changed back.</summary>
    public async Task<Outcome> StopKeepingAsync(Guid id, CancellationToken cancellationToken)
    {
        await _deciding.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!store.Read().Kept.TryGetValue(id, out var kept))
            {
                return Outcome.NotFound;
            }

            return await LiftAsync(id, kept).ConfigureAwait(false) ? Outcome.Done : Outcome.NotTaken;
        }
        finally
        {
            _deciding.Release();
        }
    }

    public void Dispose() => _deciding.Dispose();

    // Written down before anything is changed in Maintainerr, so that after a restart in the middle it is still known which exclusions were there before.
    private async Task<bool> ExcludeAsync(Guid id, IReadOnlyList<LeavingList> lists, string kind, DateTimeOffset at)
    {
        if (await maintainerr.GetExclusionsAsync(id).ConfigureAwait(false) is not { } before)
        {
            return false;
        }

        var kept = store.Change(data =>
        {
            // One that was begun and never finished knows better than Maintainerr does now what was there at the start.
            var had = data.Kept.TryGetValue(id, out var old) ? old.Done ? before.Except(old.Made).ToList() : old.Had : [.. before];
            return data.Kept[id] = new Keeping { At = at, Had = had };
        });

        var worked = true;
        foreach (var list in lists)
        {
            worked = worked && await maintainerr.ExcludeAsync(list.Id, id, kind).ConfigureAwait(false) != Excluded.No;
        }

        // Only what Maintainerr shows afterwards counts. If it can't say, nothing can be lifted later either, so that is a failure too.
        var after = await maintainerr.GetExclusionsAsync(id).ConfigureAwait(false);
        if (!worked || after is null)
        {
            await LiftAsync(id, kept).ConfigureAwait(false);
            return false;
        }

        store.Change(data => data.Kept[id] = new Keeping { At = at, Had = kept.Had, Made = after.Except(kept.Had).ToList() });
        return true;
    }

    // Lifts what keeping a title made, and forgets that it was kept. An exclusion that somebody made in Maintainerr stays.
    private async Task<bool> LiftAsync(Guid id, Keeping kept)
    {
        if (await maintainerr.GetExclusionsAsync(id).ConfigureAwait(false) is not { } now)
        {
            return false;
        }

        foreach (var exclusion in now.Where(e => kept.Made.Count > 0 || kept.Done ? kept.Made.Contains(e) : !kept.Had.Contains(e)))
        {
            if (!await maintainerr.LiftAsync(exclusion).ConfigureAwait(false))
            {
                return false;
            }
        }

        store.Change(data => data.Kept.Remove(id));
        return true;
    }

    // Tells everyone who had a say. When an admin changes their mind, those who heard the first word hear the second one too.
    private static void Decide(VoteData data, Guid id, Verdict verdict, Guid? me, IEnumerable<Guid>? users)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var old in data.Decided.Where(d => d.Value.At + _news <= now).Select(d => d.Key).ToList())
        {
            data.Decided.Remove(old);
        }

        HashSet<Guid> all = [.. users ?? []];
        if (data.Decided.TryGetValue(id, out var before))
        {
            all.UnionWith(before.Users);
        }

        all.RemoveWhere(u => u == me);                               // whoever decided it knows
        data.Decided.Remove(id);
        if (all.Count > 0)
        {
            data.Decided[id] = new Decision { Verdict = verdict, At = now, Users = all };
        }
    }

    private static bool HasBeenLetGo(VoteData data, Guid id, LeavingEntry entry) => data.LetGo.TryGetValue(id, out var stay) && stay == entry.AddedAt;

    private void When(BaseItem item, LeavingEntry entry, User user, VoteData data, HashSet<Guid> known, IWhen into)
    {
        var id = item.Id;
        into.Unfinished = unfinished.Is(user, item);
        into.Days = DaysLeft(entry);
        into.Date = entry.LeavesAt?.UtcDateTime;
        into.CanWish = !HasBeenLetGo(data, id, entry);
        if (into.CanWish && data.Wishes.TryGetValue(id, out var wish) && wish.Stay == entry.AddedAt)
        {
            into.Wishes = wish.Users.Count(known.Contains);
            into.Mine = wish.Users.Contains(user.Id);
        }
    }

    // A title can be on more than one list. The first date is the one that counts.
    internal static Dictionary<Guid, LeavingEntry> Leaving(ListsAnswer answer)
    {
        Dictionary<Guid, LeavingEntry> found = [];
        foreach (var entry in answer.Lists.SelectMany(l => l.Entries))
        {
            if (!found.TryGetValue(entry.ItemId, out var other) || (entry.LeavesAt ?? DateTimeOffset.MaxValue) < (other.LeavesAt ?? DateTimeOffset.MaxValue))
            {
                found[entry.ItemId] = entry;
            }
        }

        return found;
    }

    // Rounded up, the way Maintainerr counts, so both always say the same number.
    internal static int? DaysLeft(LeavingEntry entry) => entry.LeavesAt is { } at ? Math.Max(0, (int)Math.Ceiling((at - DateTimeOffset.UtcNow).TotalDays)) : null;

    // A season or an episode also leaves with its show.
    private static bool IsLeaving(BaseItem item, Dictionary<Guid, LeavingEntry> leaving) => leaving.ContainsKey(item.Id) || item switch
    {
        Season season => leaving.ContainsKey(season.SeriesId),
        Episode episode => leaving.ContainsKey(episode.SeriesId) || leaving.ContainsKey(episode.SeasonId),
        _ => false
    };

    private static bool CanBeVotedOn(BaseItem item) => item.GetBaseItemKind() is BaseItemKind.Movie or BaseItemKind.Series;

    private static string Kind(BaseItem item) => item.GetBaseItemKind() switch
    {
        BaseItemKind.Series => "show",
        BaseItemKind.Season => "season",
        BaseItemKind.Episode => "episode",
        _ => "movie"
    };

    private static bool StillWaiting(DateTimeOffset declined, int days) => days > 0 && declined.AddDays(Math.Min(days, 3650)) > DateTimeOffset.UtcNow;

    private static void Count(OpenVote vote, Guid me, HashSet<Guid> known, bool favorite, ITally into)
    {
        foreach (var (who, remove) in vote.Votes)
        {
            if (!known.Contains(who))
            {
                continue;                                            // that account is gone, and its vote with it
            }

            _ = remove ? into.Remove++ : into.Keep++;
            if (who == me)
            {
                into.Mine = remove ? "remove" : "keep";
            }
        }

        into.Favorite = favorite;
    }

    private bool StillWaiting(Guid id) => store.Read().Declined.TryGetValue(id, out var at) && StillWaiting(at, Settings.AskAgainDays);

    // An ask about a title that has left or is leaving anyway doesn't hold a place.
    private int OpenAsks(User user, Dictionary<Guid, LeavingEntry> leaving, VoteData? data = null) =>
        (data ?? store.Read()).Open.Count(o => o.Value.AskedBy == user.Id && !leaving.ContainsKey(o.Key) && library.GetItemById(o.Key) is not null);

    // For a show, one episode is enough. Jellyfin is asked for the first one it finds, so a long show takes no longer than a short one.
    private bool Watched(User user, BaseItem item) => item is Series
        ? library.GetItemList(new InternalItemsQuery(user)
        {
            AncestorIds = [item.Id],
            IncludeItemTypes = [BaseItemKind.Episode],
            IsPlayed = true,
            Recursive = true,
            Limit = 1,
            EnableTotalRecordCount = false,
            DtoOptions = new DtoOptions(false)
        }).Count > 0
        : item.IsPlayed(user, userData.GetUserData(user, item));

    // How many seasons go with a show. Asked for again after a while, because shows grow.
    private int? Seasons(BaseItem item)
    {
        if (item is not Series)
        {
            return null;
        }

        if (!_seasons.TryGetValue(item.Id, out var known) || known.Until < DateTimeOffset.UtcNow)
        {
            var seasons = library.GetItemList(new InternalItemsQuery
            {
                AncestorIds = [item.Id],
                IncludeItemTypes = [BaseItemKind.Season],
                IsVirtualItem = false,
                Recursive = true,
                DtoOptions = new DtoOptions(false)
            });
            _seasons[item.Id] = known = (DateTimeOffset.UtcNow.AddMinutes(10), seasons.Count(s => s.IndexNumber != 0));
        }

        return known.Count;
    }

    // Which of these somebody has as a favorite. One question for each user, and Jellyfin keeps the answers in memory.
    private HashSet<Guid> Favorites(IReadOnlyList<BaseItem> items, IReadOnlyList<User> everyone)
    {
        HashSet<Guid> found = [];
        if (items.Count == 0)
        {
            return found;
        }

        foreach (var user in everyone)
        {
            foreach (var (id, data) in userData.GetUserDataBatch(items, user))
            {
                if (data.IsFavorite)
                {
                    found.Add(id);
                }
            }
        }

        return found;
    }

    private LeavingList? ListFor(BaseItem item, IReadOnlyList<LeavingList> lists)
    {
        var folders = library.GetCollectionFolders(item).Select(f => f.Id).ToHashSet();
        var kind = Kind(item);
        return lists.Where(l => folders.Contains(l.LibraryId) && (kind == "movie") == (l.Type == "movie")).OrderByDescending(l => l.Type == kind).FirstOrDefault();
    }

    private T Describe<T>(BaseItem item)
        where T : TitleDto, new()
    {
        var dto = new T { Id = item.Id, Name = item.Name, Year = item.ProductionYear, Type = item.GetBaseItemKind().ToString() };
        var pictured = item;
        Series? series = item switch { Season s => s.Series, Episode e => e.Series, _ => null };
        if (series is not null)
        {
            dto.Name = series.Name + " · " + item.Name;
            dto.Year ??= series.ProductionYear;
            if (item is Episode || !item.HasImage(ImageType.Primary, 0))
            {
                pictured = series;
                dto.ImageId = series.Id;
            }
        }

        if (pictured.GetImageInfo(ImageType.Primary, 0) is { } picture)
        {
            dto.ImageTag = images.GetImageCacheTag(pictured, picture);
        }

        return dto;
    }
}
