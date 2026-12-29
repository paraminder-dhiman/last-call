using System;
using System.Collections.Generic;
using Jellyfin.Plugin.LastCall.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.LastCall;

/// <summary>
/// Entry point. Jellyfin finds this class and loads the plugin through it.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public static Plugin? Instance { get; private set; }

    public override string Name => "Last Call";

    public override string Description => "Shows what is leaving soon and lets users vote on removals.";

    // Never change this. Jellyfin uses it to recognise the plugin and its settings.
    public override Guid Id => Guid.Parse("61c715d2-11d6-40db-b9fa-ac9eb1efff49");

    /// <summary>The settings page, in the Dashboard's own list of plugins.</summary>
    public IEnumerable<PluginPageInfo> GetPages() =>
    [
        new PluginPageInfo
        {
            Name = "LastCall",
            DisplayName = "Last Call",
            EmbeddedResourcePath = "configPage.html",
            EnableInMainMenu = true,
            MenuIcon = "how_to_vote"
        }
    ];
}
