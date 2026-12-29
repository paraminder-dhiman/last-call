using System;

namespace Jellyfin.Plugin.LastCall.Web;

/// <summary>What File Transformation hands over: the page as it is so far.</summary>
public sealed class PageContents
{
    public string? Contents { get; set; }
}

/// <summary>
/// Adds two lines to Jellyfin's index.html while it is being served. File Transformation calls this by name.
/// </summary>
public static class PagePatch
{
    public static string Apply(PageContents page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var html = page.Contents ?? string.Empty;
        var end = html.LastIndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        if (end < 0 || html.Contains("LastCall/Files/", StringComparison.Ordinal))
        {
            return html;
        }

        // One folder up from /web, so it also works when Jellyfin lives under a path of its own.
        var add = $"<link rel=\"stylesheet\" href=\"../LastCall/Files/lastcall.css?v={PageFiles.Version}\"><script defer src=\"../LastCall/Files/lastcall.js?v={PageFiles.Version}\"></script>";
        return html.Insert(end, add);
    }
}
