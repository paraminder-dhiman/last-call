using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.LastCall.Configuration;
using MediaBrowser.Common.Net;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall.Maintainerr;

/// <summary>
/// The only place that talks to Maintainerr. Maintainerr has no sign-in, so its address and its answers stay on the server.
/// </summary>
public sealed class MaintainerrClient(IHttpClientFactory httpClientFactory, ILogger<MaintainerrClient> logger) : IDisposable
{
    private static readonly TimeSpan _keepGood = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _keepBad = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _readTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan _writeTimeout = TimeSpan.FromSeconds(60);     // an empty list is made anew in Jellyfin first, and that takes a moment

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    // The actions of Maintainerr that delete the title: delete, unmonitor and delete all, unmonitor and delete existing, delete the show if empty.
    // For the others, "do nothing" among them, a countdown would not be true.
    private static readonly int[] _deletes = [0, 1, 2, 5];

    private readonly SemaphoreSlim _one = new(1, 1);
    private (string Key, DateTimeOffset Until, ListsAnswer Answer)? _kept;

    private static PluginConfiguration Settings => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <summary>Gets a value indicating whether an address is set. Without one the plugin shows nothing at all.</summary>
    public static bool IsSetUp => !string.IsNullOrWhiteSpace(Settings.MaintainerrUrl);

    /// <summary>The Leaving soon lists, at most a minute old. Requests at the same moment share one question to Maintainerr.</summary>
    public async Task<ListsAnswer> GetListsAsync(bool fresh, CancellationToken cancellationToken)
    {
        var settings = Settings;
        var key = settings.MaintainerrUrl + "\n" + settings.ListNames;
        if (!fresh && _kept is { } kept && kept.Key == key && kept.Until > DateTimeOffset.UtcNow)
        {
            return kept.Answer;
        }

        await _one.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!fresh && _kept is { } now && now.Key == key && now.Until > DateTimeOffset.UtcNow)
            {
                return now.Answer;
            }

            var answer = await AskAsync(settings.MaintainerrUrl, settings.ListNames, CancellationToken.None).ConfigureAwait(false);
            if (!answer.Ok && (_kept is null || _kept.Value.Answer.Ok))
            {
                logger.LogWarning("Last Call can't read the lists from Maintainerr. {Problem}", answer.Problem);
            }

            _kept = (key, DateTimeOffset.UtcNow + (answer.Ok ? _keepGood : _keepBad), answer);
            return answer;
        }
        finally
        {
            _one.Release();
        }
    }

    /// <summary>Asks one address once, without keeping the answer. The Test button uses this too, with an address that isn't saved yet.</summary>
    public async Task<ListsAnswer> AskAsync(string address, string listNames, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return ListsAnswer.Failed("No address is set.");
        }

        if (!TryGetBase(address, out var root))
        {
            return ListsAnswer.Failed("That is not a web address. It should look like http://maintainerr:6246");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_readTimeout);
        try
        {
            using var client = httpClientFactory.CreateClient(NamedClient.Default);
            using var response = await client.GetAsync(new Uri(root + "/api/collections/overlay-data"), limit.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return ListsAnswer.Failed($"Something answered with {(int)response.StatusCode}. Is this Maintainerr, version 3 or newer?");
            }

            var collections = await response.Content.ReadFromJsonAsync<List<CollectionDto>>(_json, limit.Token).ConfigureAwait(false);
            return collections is null ? ListsAnswer.Failed("Maintainerr gave an empty answer. Its log says why.") : Sort(collections, listNames);
        }
        catch (JsonException)
        {
            return ListsAnswer.Failed("The answer was not a list of collections. Is this Maintainerr's address?");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ListsAnswer.Failed("No answer in time. Check the address, and that Jellyfin's server can reach it.");
        }
        catch (HttpRequestException e) when (e.HttpRequestError == HttpRequestError.SecureConnectionError)
        {
            return ListsAnswer.Failed("No secure connection is possible at this address. Maintainerr itself uses plain http, so try http instead of https.");
        }
        catch (HttpRequestException e)
        {
            return ListsAnswer.Failed("Could not connect: " + e.Message);
        }
    }

    /// <summary>Puts a title on a list by hand, so that no rule takes it off again. True only when it is really there afterwards.</summary>
    public Task<bool> AddAsync(LeavingList list, Guid itemId, string kind) => ChangeAsync(list.Id, itemId, kind, true);

    /// <summary>Takes a title off a list again. True only when it is really gone afterwards.</summary>
    public Task<bool> RemoveAsync(int listId, Guid itemId, string kind) => ChangeAsync(listId, itemId, kind, false);

    /// <summary>The exclusions that cover a title now, by their number. Empty (null) when Maintainerr can't say.</summary>
    public async Task<IReadOnlyList<int>?> GetExclusionsAsync(Guid itemId)
    {
        var found = await SendAsync<List<ExclusionDto>>(HttpMethod.Get, "/api/rules/exclusion?mediaServerId=" + itemId.ToString("N"), null).ConfigureAwait(false);
        return found?.ConvertAll(e => e.Id);
    }

    /// <summary>Tells the rules of one list to leave a title alone. It stays on the list until it is taken off as well.</summary>
    public async Task<Excluded> ExcludeAsync(int listId, Guid itemId, string kind)
    {
        var id = itemId.ToString("N");
        var body = new { mediaId = id, context = new { type = kind, id }, collectionId = listId, action = 0 };
        var status = await SendAsync<StatusDto>(HttpMethod.Post, "/api/rules/exclusion", body).ConfigureAwait(false);
        return status switch
        {
            { Code: 1 } => Excluded.Yes,
            { Result: { } why } when why.Contains("no rule group", StringComparison.OrdinalIgnoreCase) => Excluded.NoRules,
            _ => Excluded.No
        };
    }

    /// <summary>Lifts one exclusion by its number. True also when it was gone already.</summary>
    public async Task<bool> LiftAsync(int exclusionId) =>
        await SendAsync<StatusDto>(HttpMethod.Delete, "/api/rules/exclusion/" + exclusionId.ToString(CultureInfo.InvariantCulture), null).ConfigureAwait(false) is { Code: 1 };

    /// <summary>Next time, ask again.</summary>
    public void Forget() => _kept = null;

    public void Dispose() => _one.Dispose();

    private async Task<bool> ChangeAsync(int listId, Guid itemId, string kind, bool add)
    {
        if (!TryGetBase(Settings.MaintainerrUrl, out var root))
        {
            return false;
        }

        var id = itemId.ToString("N");
        var said = false;
        using var limit = new CancellationTokenSource(_writeTimeout);
        try
        {
            using var client = httpClientFactory.CreateClient(NamedClient.Default);
            var body = new { action = add ? 0 : 1, mediaId = id, context = new { type = kind, id }, collectionId = listId };
            using var response = await client.PostAsJsonAsync(new Uri(root + "/api/collections/media/add"), body, _json, limit.Token).ConfigureAwait(false);
            said = response.IsSuccessStatusCode;
            if (!said)
            {
                var why = await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false);
                logger.LogWarning("Maintainerr refused to change list {List}. {Status} {Why}", listId, (int)response.StatusCode, why.Length > 300 ? why[..300] : why);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            logger.LogWarning(e, "Maintainerr did not answer while list {List} was being changed.", listId);
        }

        // A request can run out of time and still have worked, and the other way round. The list itself settles it.
        var now = await GetListsAsync(true, CancellationToken.None).ConfigureAwait(false);
        if (!now.Ok)
        {
            return said;
        }

        // A list of seasons or episodes holds other ids than the show's, so there only Maintainerr's word counts.
        var list = now.Lists.FirstOrDefault(l => l.Id == listId);
        if (list is null || !string.Equals(list.Type, kind, StringComparison.OrdinalIgnoreCase))
        {
            return said;
        }

        return list.Entries.Any(e => e.ItemId == itemId) == add;
    }

    // For everything around exclusions. Nothing (null) means that it can't be said to have worked.
    private async Task<T?> SendAsync<T>(HttpMethod method, string path, object? body)
        where T : class
    {
        if (!TryGetBase(Settings.MaintainerrUrl, out var root))
        {
            return null;
        }

        using var limit = new CancellationTokenSource(_writeTimeout);          // it waits up to half a minute for a rule run to end
        try
        {
            using var client = httpClientFactory.CreateClient(NamedClient.Default);
            using var request = new HttpRequestMessage(method, new Uri(root + path));
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: _json);
            }

            using var response = await client.SendAsync(request, limit.Token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadFromJsonAsync<T>(_json, limit.Token).ConfigureAwait(false);
            }

            logger.LogWarning("Maintainerr answered {Status} to {Method} {Path}.", (int)response.StatusCode, method.Method, path);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException)
        {
            logger.LogWarning(e, "Maintainerr gave no useful answer to {Method} {Path}.", method.Method, path);
        }

        return null;
    }

    private static bool TryGetBase(string address, out string root)
    {
        root = address.Trim().TrimEnd('/');
        return Uri.TryCreate(root, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    private static ListsAnswer Sort(List<CollectionDto> collections, string listNames)
    {
        var names = listNames.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        List<LeavingList> lists = [];
        List<string> others = [];
        foreach (var c in collections)
        {
            var title = c.Title ?? string.Empty;
            if (!names.Any(n => title.StartsWith(n, StringComparison.OrdinalIgnoreCase)) || !Guid.TryParse(c.LibraryId, out var library))
            {
                others.Add(title);
                continue;
            }

            var days = c.IsActive && c.ArrAction is { } action && _deletes.Contains(action) ? c.DeleteAfterDays : null;
            List<LeavingEntry> entries = [];
            foreach (var m in c.Media ?? [])
            {
                if (m.AddDate is { } added && IsMember(m) && Guid.TryParse(m.MediaServerId, out var id))
                {
                    entries.Add(new LeavingEntry(id, added, days is { } d ? added.AddDays(d) : null));
                }
            }

            lists.Add(new LeavingList(c.Id, title, library, c.Type ?? "movie", days, entries));
        }

        return new ListsAnswer(true, lists, others, null);
    }

    // Maintainerr also lists titles that only sit in a shared collection and that it will not act on.
    private static bool IsMember(MediaDto m)
    {
        var byHand = (m.ManualMembershipSource is not null || m.IsManual == true) && m.ManualMembershipSource != "automatic";
        return byHand || (m.IncludedByRule ?? m.IsManual != true);
    }
}
