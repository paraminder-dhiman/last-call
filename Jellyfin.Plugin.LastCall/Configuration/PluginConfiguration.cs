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

    /// <summary>Gets or sets how many months a declined title can't be asked for again. 0 means no wait.</summary>
    public int AskAgainMonths { get; set; } = 3;
}
