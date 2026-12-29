using System;
using System.Text.Json.Serialization;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.LastCall.Configuration;

/// <summary>
/// The plugin's settings, as the settings page saves them. Only admins can read or change them.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets where Maintainerr answers, as Jellyfin's server reaches it. Never sent to a browser that isn't an admin's.</summary>
    public string MaintainerrUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the lists that count, one to a line. A line also matches every list whose name begins with it.</summary>
    public string ListNames { get; set; } = "Leaving soon";

    /// <summary>Gets or sets how many days a declined title can't be asked for again. 0 means no wait.</summary>
    public int AskAgainDays { get; set; } = 90;

    /// <summary>
    /// Sets the wait from a settings file of version 0.1.0, which counted it in months. It is read from there once and never written again.
    /// </summary>
    [JsonIgnore]
    public int? AskAgainMonths
    {
        get => null;
        set => AskAgainDays = value is { } months ? Math.Clamp(months, 0, 120) * 30 : AskAgainDays;
    }

    /// <summary>Gets or sets how many asks one user can have open at the same time. 0 means no limit. Admins have none.</summary>
    public int MostOpenAsks { get; set; } = 5;

    /// <summary>Gets or sets the address of a Discord webhook. Empty means that nothing is sent. Whoever has it can post in that channel, so it only ever goes to an admin's settings page.</summary>
    public string DiscordWebhook { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether Discord hears about a new ask.</summary>
    public bool DiscordAsked { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether Discord hears about a title with three days left.</summary>
    public bool DiscordSoon { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether Discord hears about a title that has left.</summary>
    public bool DiscordLeft { get; set; } = true;

    /// <summary>Keeps the old setting out of the settings file. The name is the one that .NET looks for.</summary>
    /// <returns>Always false.</returns>
    public bool ShouldSerializeAskAgainMonths() => false;
}
