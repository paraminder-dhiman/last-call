using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.LastCall.Arr;
using Jellyfin.Plugin.LastCall.Discord;
using Jellyfin.Plugin.LastCall.History;
using Jellyfin.Plugin.LastCall.Maintainerr;
using Jellyfin.Plugin.LastCall.Reports;
using Jellyfin.Plugin.LastCall.Web;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.LastCall.Api;

/// <summary>
/// Everything under /LastCall. Every address needs a signed-in user, and the ones that decide or show settings need an admin.
/// </summary>
[ApiController]
[Authorize]
[Route("LastCall")]
[Produces("application/json")]
public class LastCallController(LastCallService service, MaintainerrClient maintainerr, HistoryStore history, ReportService reports, ArrClient arr, KeyStore keys, Lookout lookout, DiscordClient discord, PageLoader page, IUserManager users) : ControllerBase
{
    private const string UserIdClaim = "Jellyfin-UserId";            // the names Jellyfin gives them
    private const string AdminRole = "Administrator";

    [HttpGet("State")]
    public async Task<ActionResult<StateDto>> GetState(CancellationToken cancellationToken) =>
        Me() is { } user ? await service.GetStateAsync(user, User.IsInRole(AdminRole), cancellationToken).ConfigureAwait(false) : Forbid();

    [HttpGet("Items/{id}")]
    public async Task<ActionResult<ItemDto>> GetItem([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        if (Me() is not { } user)
        {
            return Forbid();
        }

        return await service.GetItemAsync(user, User.IsInRole(AdminRole), id, cancellationToken).ConfigureAwait(false) is { } item ? item : NotFound();
    }

    [HttpPost("Votes/{id}")]
    public async Task<ActionResult> Vote([FromRoute] Guid id, [FromBody] VoteBody body, CancellationToken cancellationToken)
    {
        if (Me() is not { } user)
        {
            return Forbid();
        }

        return body.Vote is "remove" or "keep" ? Say(await service.VoteAsync(user, User.IsInRole(AdminRole), id, body.Vote == "remove", cancellationToken).ConfigureAwait(false)) : BadRequest();
    }

    [HttpDelete("Votes/{id}")]
    public ActionResult TakeBack([FromRoute] Guid id) => Me() is { } user ? Say(service.TakeBack(user, id)) : Forbid();

    [HttpPost("Me")]
    public ActionResult SetMe([FromBody] MeBody body)
    {
        if (Me() is not { } user)
        {
            return Forbid();
        }

        service.SetRow(user, body.Row);
        return Say(Outcome.Done);
    }

    /// <summary>This user has looked at what was closed in a tab of the window.</summary>
    [HttpPost("Me/Seen")]
    public ActionResult SetSeen([FromBody] SeenBody body)
    {
        if (Me() is not { } user)
        {
            return Forbid();
        }

        if (body.Tab == "reports")
        {
            reports.Seen(user);
        }
        else
        {
            service.Seen(user);
        }

        return Say(Outcome.Done);
    }

    /// <summary>A user reports a problem with a movie, a season or an episode. Here the id is the one of the title, everywhere else the one of the report.</summary>
    [HttpPost("Reports/{id}")]
    public async Task<ActionResult> Report([FromRoute] Guid id, [FromBody] ReportBody body, CancellationToken cancellationToken)
    {
        if (Me() is not { } user)
        {
            return Forbid();
        }

        return Enum.TryParse<Reason>(body.Reason, out var reason) && Enum.IsDefined(reason) ? Say(await service.ReportAsync(user, User.IsInRole(AdminRole), id, reason, body.Note, cancellationToken).ConfigureAwait(false)) : BadRequest();
    }

    [HttpPost("Reports/{id}/Join")]
    public ActionResult Join([FromRoute] Guid id) => Me() is { } user ? Say(reports.Join(user, id)) : Forbid();

    [HttpDelete("Reports/{id}")]
    public ActionResult TakeReportBack([FromRoute] Guid id) => Me() is { } user ? Say(reports.TakeBack(user, id)) : Forbid();

    [HttpPost("Reports/{id}/Check")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult> CheckOthers([FromRoute] Guid id) => Say(await reports.CheckAsync(id).ConfigureAwait(false));

    /// <summary>Deletes the file of a reported title, blocks its release and has a new one searched for.</summary>
    [HttpPost("Reports/{id}/Replace")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult> Replace([FromRoute] Guid id) => Say(await reports.ReplaceAsync(id).ConfigureAwait(false));

    [HttpPost("Reports/{id}/Fixed")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public ActionResult Fixed([FromRoute] Guid id) => Say(reports.Close(Me()?.Id, id, Ending.Fixed));

    [HttpPost("Reports/{id}/Decline")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public ActionResult DeclineReport([FromRoute] Guid id) => Say(reports.Close(Me()?.Id, id, Ending.Declined));

    [HttpPost("Reports/{id}/Search")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult> SearchAgain([FromRoute] Guid id) => Say(await reports.SearchAgainAsync(id).ConfigureAwait(false));

    [HttpPost("Reports/{id}/Close")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public ActionResult CloseReport([FromRoute] Guid id) => Say(reports.Close(Me()?.Id, id, Ending.Closed));

    /// <summary>For the settings page: which of the two apps have a key. Never the keys.</summary>
    [HttpGet("Apps")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public ActionResult<AppsDto> GetApps() => new AppsDto { Radarr = keys.Get(App.Radarr).Length > 0, Sonarr = keys.Get(App.Sonarr).Length > 0 };

    /// <summary>Saves new keys. An app without an address is disconnected, and its key is forgotten.</summary>
    [HttpPost("Apps")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public ActionResult<AppsDto> SetApps([FromBody] AppsBody body)
    {
        var typed = new Dictionary<App, string> { [App.Radarr] = (body.Radarr ?? string.Empty).Trim(), [App.Sonarr] = (body.Sonarr ?? string.Empty).Trim() };
        if (typed.Values.Any(k => k.Length > 0 && !ArrClient.IsKey(k)))
        {
            return BadRequest();
        }

        foreach (var (app, key) in typed)
        {
            if (string.IsNullOrWhiteSpace(ArrClient.AddressOf(app)))
            {
                keys.Set(app, string.Empty);
            }
            else if (key.Length > 0)
            {
                keys.Set(app, key);
            }
        }

        return GetApps();
    }

    [HttpPost("Apps/{app}/Test")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult<TestedDto>> TestApp([FromRoute] string app, [FromBody] AppTestBody body, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<App>(app, out var which) || !Enum.IsDefined(which))
        {
            return NotFound();
        }

        var problem = await arr.TestAsync(which, body.Address ?? string.Empty, body.Key ?? string.Empty, cancellationToken).ConfigureAwait(false);
        return new TestedDto { Ok = problem is null, Problem = problem };
    }

    [HttpPost("Votes/{id}/Approve")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult> Approve([FromRoute] Guid id, CancellationToken cancellationToken) => Say(await service.ApproveAsync(Me()?.Id, id, cancellationToken).ConfigureAwait(false));

    [HttpPost("Votes/{id}/Decline")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult> Decline([FromRoute] Guid id, CancellationToken cancellationToken) => Say(await service.DeclineAsync(Me()?.Id, id, cancellationToken).ConfigureAwait(false));

    [HttpPost("Leaving/{id}/Undo")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult> Undo([FromRoute] Guid id, CancellationToken cancellationToken) => Say(await service.UndoAsync(Me()?.Id, id, cancellationToken).ConfigureAwait(false));

    /// <summary>A user would like to keep a title that is leaving.</summary>
    [HttpPost("Leaving/{id}/Wish")]
    public async Task<ActionResult> Wish([FromRoute] Guid id, CancellationToken cancellationToken) =>
        Me() is { } user ? Say(await service.WishAsync(user, id, cancellationToken).ConfigureAwait(false)) : Forbid();

    [HttpDelete("Leaving/{id}/Wish")]
    public ActionResult TakeWishBack([FromRoute] Guid id) => Me() is { } user ? Say(service.TakeWishBack(user, id)) : Forbid();

    [HttpPost("Leaving/{id}/Keep")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult> Keep([FromRoute] Guid id, CancellationToken cancellationToken) => Say(await service.KeepAsync(Me()?.Id, id, cancellationToken).ConfigureAwait(false));

    [HttpPost("Leaving/{id}/LetGo")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult> LetGo([FromRoute] Guid id, CancellationToken cancellationToken) => Say(await service.LetGoAsync(Me()?.Id, id, cancellationToken).ConfigureAwait(false));

    [HttpPost("Kept/{id}/Stop")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult> StopKeeping([FromRoute] Guid id, CancellationToken cancellationToken) => Say(await service.StopKeepingAsync(id, cancellationToken).ConfigureAwait(false));

    /// <summary>How many bytes each title in the admin's window takes on disk. A title whose size isn't known is left out.</summary>
    [HttpGet("Sizes")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult<Dictionary<string, long>>> GetSizes(CancellationToken cancellationToken) =>
        Me() is { } user ? await service.GetSizesAsync(user, cancellationToken).ConfigureAwait(false) : Forbid();

    /// <summary>For the settings page: can Maintainerr be reached at this address, and which lists count.</summary>
    [HttpPost("Test")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult<CheckDto>> Test([FromBody] TestBody body, CancellationToken cancellationToken)
    {
        var answer = await maintainerr.AskAsync(body.Address, body.ListNames, cancellationToken).ConfigureAwait(false);
        var dto = new CheckDto { Ok = answer.Ok, Problem = answer.Problem };
        dto.Lists.AddRange(answer.Lists.Select(l => l.Title));
        dto.OtherLists.AddRange(answer.OtherLists);
        return dto;
    }

    /// <summary>For the settings page: does the plugin reach Jellyfin's pages.</summary>
    [HttpGet("Page")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public ActionResult<PageStatusDto> GetPage() => new PageStatusDto { Ready = page.Ready, Problem = page.Problem, DiscordProblem = lookout.DiscordProblem };

    /// <summary>For the settings page: what left and what was decided.</summary>
    [HttpGet("History")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public ActionResult<HistoryDto> GetHistory()
    {
        var book = history.Read();
        var dto = new HistoryDto { LeftCount = book.LeftCount, LeftBytes = book.LeftBytes };
        dto.Lines.AddRange(Enumerable.Reverse(book.Log));
        return dto;
    }

    [HttpDelete("History")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public ActionResult ClearHistory()
    {
        history.Clear();
        return Say(Outcome.Done);
    }

    /// <summary>For the settings page: sends one message, so the server's owner sees that the webhook works.</summary>
    [HttpPost("Discord/Test")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public async Task<ActionResult<DiscordDto>> TestDiscord([FromBody] DiscordBody body, CancellationToken cancellationToken)
    {
        var sent = await discord.SendAsync(body.Address, "Last Call can post here.", cancellationToken).ConfigureAwait(false);
        return new DiscordDto { Ok = sent.Ok, Problem = sent.Problem };
    }

    /// <summary>The two files that run in the browser. They hold nothing private, and Jellyfin's page loads them before anyone signs in.</summary>
    [HttpGet("Files/{name}")]
    [AllowAnonymous]
    public ActionResult GetFile([FromRoute] string name)
    {
        if (PageFiles.Find(name) is not { } file)
        {
            return NotFound();
        }

        // The page asks for them with the version in the address, so a new version is never held back by an old copy.
        Response.Headers.CacheControl = Request.Query["v"] == PageFiles.Version ? "public, max-age=31536000, immutable" : "no-cache";
        return File(file.Content, file.Type);
    }

    private User? Me() => Guid.TryParse(User.FindFirst(UserIdClaim)?.Value, out var id) && id != Guid.Empty ? users.GetUserById(id) : null;

    private ObjectResult Say(Outcome outcome) => StatusCode(
        outcome switch
        {
            Outcome.Done => StatusCodes.Status200OK,
            Outcome.NotFound => StatusCodes.Status404NotFound,
            Outcome.NotAllowed or Outcome.Changed => StatusCodes.Status409Conflict,
            Outcome.Working => StatusCodes.Status202Accepted,
            Outcome.TooMany => StatusCodes.Status429TooManyRequests,
            Outcome.NoList or Outcome.NotKnown => StatusCodes.Status422UnprocessableEntity,
            _ => StatusCodes.Status502BadGateway
        },
        new { Result = outcome.ToString() });
}
