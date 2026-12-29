using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.LastCall.Discord;

/// <summary>How sending ended. <paramref name="Again"/> is when it may be tried again, if it is known that nothing arrived.</summary>
public sealed record Sent(bool Ok, string? Problem, TimeSpan? Again);

/// <summary>
/// The only place that talks to Discord. Whoever has a webhook's address can post in that channel, so the address is a secret:
/// no log, no error text and no page but the admin's own settings ever holds it. That is also why this doesn't use Jellyfin's shared clients, which write the addresses they call into the log.
/// </summary>
public sealed partial class DiscordClient(HttpMessageHandler handler) : IDisposable
{
    private const int MostCharacters = 1900;                         // Discord takes 2000

    private static readonly string[] _hosts = ["discord.com", "discordapp.com", "canary.discord.com", "ptb.discord.com"];
    private readonly HttpClient _client = new(handler) { Timeout = TimeSpan.FromSeconds(15) };

    public DiscordClient()
        : this(new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
    }

    /// <summary>Is this a webhook of Discord's own? Nothing is ever sent anywhere else.</summary>
    public static bool TryRead(string? address, out Uri webhook)
    {
        webhook = null!;
        if (!Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.IsDefaultPort
            || uri.UserInfo.Length > 0
            || !_hosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase)
            || !WebhookPath().IsMatch(uri.AbsolutePath))
        {
            return false;
        }

        // A webhook can post into one thread of its channel. Nothing else in the address is taken along.
        var thread = ThreadId().Match(uri.Query);
        webhook = new Uri($"https://{uri.Host}{uri.AbsolutePath.TrimEnd('/')}?wait=true{(thread.Success ? "&thread_id=" + thread.Groups[1].Value : string.Empty)}");
        return true;
    }

    /// <summary>Makes a title harmless in a message: no bold, no links, no mentions, one line.</summary>
    public static string Plain(string text)
    {
        StringBuilder safe = new();
        foreach (var c in text.Length > 150 ? text[..150] + "…" : text)
        {
            if (char.IsControl(c))
            {
                safe.Append(' ');
                continue;
            }

            if ("\\*_~`|>#[]()<@:-".Contains(c, StringComparison.Ordinal))
            {
                safe.Append('\\');
            }

            safe.Append(c);
        }

        return safe.ToString();
    }

    public static bool Fits(int characters) => characters <= MostCharacters;

    public async Task<Sent> SendAsync(string? address, string text, CancellationToken cancellationToken)
    {
        if (!TryRead(address, out var webhook))
        {
            return new Sent(false, "That is not the address of a Discord webhook. It should begin with https://discord.com/api/webhooks/", null);
        }

        try
        {
            // No mention can ring anyone, whatever a title says. 4 leaves out previews of links.
            var body = new Message(text, new Mentions([]), 4);
            using var response = await _client.PostAsJsonAsync(webhook, body, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return new Sent(true, null, null);
            }

            return response.StatusCode switch
            {
                HttpStatusCode.TooManyRequests => new Sent(false, "Discord asks to wait a moment.", await WaitAsync(response, cancellationToken).ConfigureAwait(false)),
                HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new Sent(false, "Discord doesn't know this webhook. It may have been deleted.", null),
                >= HttpStatusCode.InternalServerError => new Sent(false, $"Discord answered with {(int)response.StatusCode}.", TimeSpan.FromMinutes(5)),
                _ => new Sent(false, $"Discord answered with {(int)response.StatusCode}.", null)
            };
        }
        catch (HttpRequestException e)
        {
            // Never the message of the exception. Where the connection never came about, nothing can have arrived.
            var before = e.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError;
            return new Sent(false, "Discord can't be reached from this server.", before ? TimeSpan.FromMinutes(5) : null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new Sent(false, "Discord gave no answer in time.", null);
        }
    }

    public void Dispose() => _client.Dispose();

    private static async Task<TimeSpan> WaitAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var seconds = response.Headers.RetryAfter?.Delta?.TotalSeconds;
        if (seconds is null)
        {
            try
            {
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                seconds = body.RootElement.TryGetProperty("retry_after", out var after) && after.TryGetDouble(out var value) ? value : null;
            }
            catch (JsonException)
            {
                // then the usual wait
            }
        }

        return TimeSpan.FromSeconds(Math.Clamp(seconds ?? 60, 1, 3600));
    }

    [GeneratedRegex(@"^/api(/v\d{1,2})?/webhooks/\d{5,25}/[A-Za-z0-9_-]{20,200}/?$")]
    private static partial Regex WebhookPath();

    [GeneratedRegex(@"[?&]thread_id=(\d{5,25})(&|$)")]
    private static partial Regex ThreadId();

    private sealed record Message([property: JsonPropertyName("content")] string Content, [property: JsonPropertyName("allowed_mentions")] Mentions Mentions, [property: JsonPropertyName("flags")] int Flags);

    private sealed record Mentions([property: JsonPropertyName("parse")] string[] Parse);
}
