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
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall.Arr;

/// <summary>
/// The only place that talks to Radarr and Sonarr. An API key gives full control of them, so this does only what is written here:
/// look up titles, files and history, delete given files, mark given downloads as failed, monitor given titles and search for them.
/// It has its own client, which follows no redirects, so a key never ends up at another address.
/// </summary>
public sealed class ArrClient(KeyStore keys, ILogger<ArrClient> logger) : IDisposable
{
    private static readonly TimeSpan _quick = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _slow = TimeSpan.FromMinutes(4);          // deleting a season, and a search that asks every indexer

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    private readonly HttpClient _client = new(new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = Timeout.InfiniteTimeSpan };

    private static PluginConfiguration Settings => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    public bool IsSetUp(App app) => TryGetBase(AddressOf(app), out _) && keys.Get(app).Length > 0;

    public static string AddressOf(App app) => (app == App.Radarr ? Settings.RadarrUrl : Settings.SonarrUrl) ?? string.Empty;

    /// <summary>A key is sent as part of a request's head, so only plain characters can be one.</summary>
    public static bool IsKey(string key) => key.Length is > 0 and <= 200 && key.All(c => c is > ' ' and < (char)127);

    /// <summary>For the Test button. Nothing (null) means that it works.</summary>
    public async Task<string?> TestAsync(App app, string address, string typed, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return "No address is set.";
        }

        if (!TryGetBase(address, out var root))
        {
            return "That is not a web address. It should look like http://" + (app == App.Radarr ? "radarr:7878" : "sonarr:8989");
        }

        var key = string.IsNullOrWhiteSpace(typed) ? keys.Get(app) : typed.Trim();
        if (key.Length == 0)
        {
            return "No API key is set.";
        }

        if (!IsKey(key))
        {
            return "That can't be an API key.";
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_quick);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(root + "/api/v3/system/status"));
            request.Headers.Add("X-Api-Key", key);
            using var response = await _client.SendAsync(request, limit.Token).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            if (status is 401 or 403)
            {
                return $"{app} answers, but it refuses this API key.";
            }

            if (status is >= 300 and < 400)
            {
                return "The address sends Last Call on to another one. Enter the full address, with the part after the slash if there is one.";
            }

            if (!response.IsSuccessStatusCode)
            {
                return $"Something answered with {status}. Is this {app}?";
            }

            var said = await response.Content.ReadFromJsonAsync<StatusDto>(_json, limit.Token).ConfigureAwait(false);
            return said?.AppName is { Length: > 0 } name && !string.Equals(name, app.ToString(), StringComparison.OrdinalIgnoreCase) ? $"This is {name}, not {app}." : null;
        }
        catch (JsonException)
        {
            return $"The answer was not from {app}. Is the address complete?";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return "No answer in time. Check the address, and that Jellyfin's server can reach it.";
        }
        catch (HttpRequestException e) when (e.HttpRequestError == HttpRequestError.SecureConnectionError)
        {
            return "No secure connection is possible at this address. Try http instead of https.";
        }
        catch (HttpRequestException e)
        {
            return "Could not connect: " + e.Message;
        }
    }

    public Task<ArrAnswer<List<MovieDto>>> MoviesAsync(int tmdb) => SendAsync<List<MovieDto>>(App.Radarr, HttpMethod.Get, "movie?tmdbId=" + Text(tmdb));

    public Task<ArrAnswer<List<SeriesDto>>> SeriesAsync(int tvdb) => SendAsync<List<SeriesDto>>(App.Sonarr, HttpMethod.Get, "series?tvdbId=" + Text(tvdb));

    public Task<ArrAnswer<List<EpisodeDto>>> EpisodesAsync(int series, int season) => SendAsync<List<EpisodeDto>>(App.Sonarr, HttpMethod.Get, $"episode?seriesId={Text(series)}&seasonNumber={Text(season)}");

    /// <summary>All files of a movie or a show.</summary>
    public Task<ArrAnswer<List<FileDto>>> FilesAsync(App app, int title) => SendAsync<List<FileDto>>(app, HttpMethod.Get, (app == App.Radarr ? "moviefile?movieId=" : "episodefile?seriesId=") + Text(title));

    public Task<ArrAnswer<List<EventDto>>> HistoryAsync(App app, int title, int? season) =>
        SendAsync<List<EventDto>>(app, HttpMethod.Get, app == App.Radarr ? "history/movie?movieId=" + Text(title) : $"history/series?seriesId={Text(title)}&seasonNumber={Text(season ?? 0)}");

    /// <summary>Deletes files. Whether they are really gone has to be looked up afterwards.</summary>
    public async Task<bool> DeleteAsync(App app, IReadOnlyList<int> files)
    {
        var kind = app == App.Radarr ? "moviefile" : "episodefile";
        if (files.Count == 1)
        {
            return (await SendAsync<JsonElement>(app, HttpMethod.Delete, $"{kind}/{Text(files[0])}", null, true).ConfigureAwait(false)).Ok;
        }

        object body = app == App.Radarr ? new { movieFileIds = files } : new { episodeFileIds = files };
        return (await SendAsync<JsonElement>(app, HttpMethod.Delete, kind + "/bulk", body, true).ConfigureAwait(false)).Ok;
    }

    /// <summary>Marks a download as failed, which puts its release on the blocklist. True also when that line of the history is gone.</summary>
    public async Task<bool> FailAsync(App app, int grab)
    {
        var answer = await SendAsync<JsonElement>(app, HttpMethod.Post, "history/failed/" + Text(grab), new { }).ConfigureAwait(false);
        return answer.Ok || answer.Status == 404;
    }

    public async Task<bool> MonitorAsync(App app, int title, IReadOnlyList<int> episodes) => app == App.Radarr
        ? (await SendAsync<JsonElement>(app, HttpMethod.Put, "movie/editor", new { movieIds = new[] { title }, monitored = true }).ConfigureAwait(false)).Ok
        : (await SendAsync<JsonElement>(app, HttpMethod.Put, "episode/monitor", new { episodeIds = episodes, monitored = true }).ConfigureAwait(false)).Ok;

    public async Task<bool> SearchAsync(App app, int title, int? season, IReadOnlyList<int> episodes)
    {
        object command = app == App.Radarr ? new { name = "MoviesSearch", movieIds = new[] { title } }
            : season is { } number ? new { name = "SeasonSearch", seriesId = title, seasonNumber = number }
            : new { name = "EpisodeSearch", episodeIds = episodes };
        return (await SendAsync<JsonElement>(app, HttpMethod.Post, "command", command).ConfigureAwait(false)).Ok;
    }

    public Task<ArrAnswer<List<CommandDto>>> CommandsAsync(App app) => SendAsync<List<CommandDto>>(app, HttpMethod.Get, "command");

    /// <summary>Does the app search by itself after a download was marked as failed?</summary>
    public async Task<bool> SearchesByItselfAsync(App app) => (await SendAsync<DownloadConfigDto>(app, HttpMethod.Get, "config/downloadclient").ConfigureAwait(false)).Value?.AutoRedownloadFailed ?? true;

    /// <summary>Asks every indexer what there is. Changes nothing, and can take a minute or more.</summary>
    public Task<ArrAnswer<List<ReleaseDto>>> ReleasesAsync(App app, int title, int? season, int episode) => SendAsync<List<ReleaseDto>>(
        app,
        HttpMethod.Get,
        app == App.Radarr ? "release?movieId=" + Text(title) : season is { } number ? $"release?seriesId={Text(title)}&seasonNumber={Text(number)}" : "release?episodeId=" + Text(episode),
        null,
        true);

    public void Dispose() => _client.Dispose();

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static bool TryGetBase(string address, out string root)
    {
        root = address.Trim().TrimEnd('/');
        return Uri.TryCreate(root, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Query.Length == 0 && uri.UserInfo.Length == 0;
    }

    private async Task<ArrAnswer<T>> SendAsync<T>(App app, HttpMethod method, string path, object? body = null, bool slow = false)
    {
        var key = keys.Get(app);
        if (!TryGetBase(AddressOf(app), out var root) || !IsKey(key))
        {
            return new ArrAnswer<T>(false, 0, default);
        }

        using var limit = new CancellationTokenSource(slow ? _slow : _quick);
        var status = 0;
        try
        {
            using var request = new HttpRequestMessage(method, new Uri($"{root}/api/v3/{path}"));
            request.Headers.Add("X-Api-Key", key);
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, body.GetType(), options: _json);
            }

            using var response = await _client.SendAsync(request, limit.Token).ConfigureAwait(false);
            status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("{App} answered {Status} to {Method} {Path}.", app, status, method.Method, path);
                return new ArrAnswer<T>(false, status, default);
            }

            // What changes something is often answered with nothing at all. That it worked is enough there.
            if (method != HttpMethod.Get)
            {
                return new ArrAnswer<T>(true, status, default);
            }

            var value = await response.Content.ReadFromJsonAsync<T>(_json, limit.Token).ConfigureAwait(false);
            return new ArrAnswer<T>(value is not null, status, value);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException)
        {
            logger.LogWarning("{App} gave no useful answer to {Method} {Path}. {Why}", app, method.Method, path, e.Message);
            return new ArrAnswer<T>(false, status, default);
        }
    }
}
