using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.LastCall.Api;
using Jellyfin.Plugin.LastCall.Maintainerr;
using Jellyfin.Plugin.LastCall.Votes;
using MediaBrowser.Controller.Drawing;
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
    NoList,
    NotTaken
}

/// <summary>
/// The rules of the plugin: what a user sees, who may ask, who may vote, and what an admin's word does.
/// </summary>
public sealed class LastCallService(
    MaintainerrClient maintainerr,
    VoteStore store,
    ILibraryManager library,
    IUserManager users,
    IUserDataManager userData,
    IImageProcessor images,
    ILogger<LastCallService> logger) : IDisposable
{
    private readonly SemaphoreSlim _deciding = new(1, 1);

    /// <summary>All that the home page, the window and the icon need. Only titles this user may see.</summary>
    public async Task<StateDto> GetStateAsync(User user, bool admin, CancellationToken cancellationToken)
    {
        var data = store.Read();
        var state = new StateDto { Admin = admin, Row = !data.RowOff.Contains(user.Id) };
        if (!MaintainerrClient.IsSetUp)
        {
            return state;
        }

        var answer = await maintainerr.GetListsAsync(false, cancellationToken).ConfigureAwait(false);
        var leaving = Leaving(answer);
        foreach (var (id, entry) in leaving.OrderBy(l => l.Value.LeavesAt ?? DateTimeOffset.MaxValue).ThenBy(l => l.Value.AddedAt))
        {
            if (library.GetItemById<BaseItem>(id, user) is { } item)
            {
                var dto = Describe<LeavingDto>(item);
                dto.Days = DaysLeft(entry);
                dto.Date = entry.LeavesAt?.UtcDateTime;
                dto.Undo = admin && data.Approved.ContainsKey(id);
                state.Leaving.Add(dto);
            }
        }

        List<(BaseItem Item, OpenVote Vote)> open = [];
        foreach (var (id, vote) in data.Open.OrderBy(v => v.Value.AskedAt))
        {
            if (!leaving.ContainsKey(id) && library.GetItemById<BaseItem>(id, user) is { } item)
            {
                open.Add((item, vote));
            }
        }

        var everyone = users.GetUsers().ToList();
        var favorites = Favorites(open.ConvertAll(o => o.Item), everyone);
        var known = everyone.Select(u => u.Id).ToHashSet();
        foreach (var (item, vote) in open)
        {
            var dto = Describe<VoteDto>(item);
            Count(vote, user.Id, known, favorites.Contains(item.Id), dto);
            state.Votes.Add(dto);
        }

        return state;
    }

    /// <summary>What the page of one title needs. Empty when this user may not see it.</summary>
    public async Task<ItemDto?> GetItemAsync(User user, Guid id, CancellationToken cancellationToken)
    {
        if (library.GetItemById<BaseItem>(id, user) is not { } item)
        {
            return null;
        }

        var dto = new ItemDto { Name = item.Name };
        if (!MaintainerrClient.IsSetUp || !CanBeVotedOn(item))
        {
            return dto;
        }

        var leaving = Leaving(await maintainerr.GetListsAsync(false, cancellationToken).ConfigureAwait(false));
        if (leaving.TryGetValue(id, out var entry))
        {
            dto.Leaving = new WhenDto { Days = DaysLeft(entry), Date = entry.LeavesAt?.UtcDateTime };
            return dto;
        }

        var everyone = users.GetUsers().ToList();
        dto.Favorite = Favorites([item], everyone).Contains(id);
        if (store.Read().Open.TryGetValue(id, out var vote))
        {
            dto.Vote = new TallyDto();
            Count(vote, user.Id, everyone.Select(u => u.Id).ToHashSet(), dto.Favorite, dto.Vote);
        }
        else
        {
            dto.CanAsk = Watched(user, item) && !StillWaiting(id);
        }

        return dto;
    }

    /// <summary>
    /// Votes on a title. The first vote on a title is the ask itself, and that one needs more: the user has watched it, and it wasn't declined a short while ago.
    /// </summary>
    public async Task<Outcome> VoteAsync(User user, Guid id, bool remove, CancellationToken cancellationToken)
    {
        if (!MaintainerrClient.IsSetUp || library.GetItemById<BaseItem>(id, user) is not { } item || !CanBeVotedOn(item))
        {
            return Outcome.NotFound;
        }

        if (Leaving(await maintainerr.GetListsAsync(false, cancellationToken).ConfigureAwait(false)).ContainsKey(id) || Favorites([item], users.GetUsers().ToList()).Contains(id))
        {
            return Outcome.NotAllowed;
        }

        var mayAsk = remove && Watched(user, item) && !StillWaiting(id);
        return store.Change(data =>
        {
            if (!data.Open.TryGetValue(id, out var vote))
            {
                if (!mayAsk)
                {
                    return Outcome.NotAllowed;
                }

                data.Open[id] = vote = new OpenVote { AskedAt = DateTimeOffset.UtcNow };
                data.Declined.Remove(id);
            }

            vote.Votes[user.Id] = remove;
            return Outcome.Done;
        });
    }

    /// <summary>Takes back a user's own vote. When nobody's vote is left, the question is gone too.</summary>
    public Outcome TakeBack(User user, Guid id) => store.Change(data =>
    {
        if (data.Open.TryGetValue(id, out var vote) && vote.Votes.Remove(user.Id) && vote.Votes.Count == 0)
        {
            data.Open.Remove(id);
        }

        return Outcome.Done;
    });

    /// <summary>The home row or the icon, for one user.</summary>
    public void SetRow(User user, bool on) => store.Change(data => on ? data.RowOff.Remove(user.Id) : data.RowOff.Add(user.Id));

    /// <summary>
    /// The admin says yes. The vote closes only once the title is really on the list, so a Maintainerr that is down loses nothing.
    /// </summary>
    public async Task<Outcome> ApproveAsync(Guid id, CancellationToken cancellationToken)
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

            if (!await maintainerr.AddAsync(list, id, Kind(item)).ConfigureAwait(false))
            {
                return Outcome.NotTaken;
            }

            store.Change(data =>
            {
                data.Declined.Remove(id);
                data.Approved[id] = new Approval { ListId = list.Id, At = DateTimeOffset.UtcNow };
                return data.Open.Remove(id);
            });
            logger.LogInformation("{Name} was approved for removal and is on the list {List}.", item.Name, list.Title);
            return Outcome.Done;
        }
        finally
        {
            _deciding.Release();
        }
    }

    /// <summary>The admin says no. The title stays, and the wait before the next ask begins.</summary>
    public async Task<Outcome> DeclineAsync(Guid id, CancellationToken cancellationToken)
    {
        await _deciding.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return store.Change(data =>
            {
                if (!data.Open.Remove(id))
                {
                    return Outcome.NotFound;
                }

                data.Declined[id] = DateTimeOffset.UtcNow;
                return Outcome.Done;
            });
        }
        finally
        {
            _deciding.Release();
        }
    }

    /// <summary>The admin takes an approval back, and the title comes off the list. Only for titles that a vote put there.</summary>
    public async Task<Outcome> UndoAsync(Guid id, CancellationToken cancellationToken)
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

            store.Change(data => data.Approved.Remove(id));
            return Outcome.Done;
        }
        finally
        {
            _deciding.Release();
        }
    }

    public void Dispose() => _deciding.Dispose();

    // A title can be on more than one list. The first date is the one that counts.
    private static Dictionary<Guid, LeavingEntry> Leaving(ListsAnswer answer)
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
    private static int? DaysLeft(LeavingEntry entry) => entry.LeavesAt is { } at ? Math.Max(0, (int)Math.Ceiling((at - DateTimeOffset.UtcNow).TotalDays)) : null;

    private static bool CanBeVotedOn(BaseItem item) => item.GetBaseItemKind() is BaseItemKind.Movie or BaseItemKind.Series;

    private static string Kind(BaseItem item) => item.GetBaseItemKind() == BaseItemKind.Series ? "show" : "movie";

    private static bool StillWaiting(DateTimeOffset declined, int months) => months > 0 && declined.AddMonths(Math.Min(months, 1200)) > DateTimeOffset.UtcNow;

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

    private bool StillWaiting(Guid id) => store.Read().Declined.TryGetValue(id, out var at) && StillWaiting(at, Plugin.Instance?.Configuration.AskAgainMonths ?? 0);

    private bool Watched(User user, BaseItem item) => item.IsPlayed(user, userData.GetUserData(user, item));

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
