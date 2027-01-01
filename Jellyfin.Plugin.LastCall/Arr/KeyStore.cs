using System;
using System.IO;
using Jellyfin.Plugin.LastCall.Votes;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall.Arr;

/// <summary>The two apps that fetch the files: Radarr for movies, Sonarr for shows.</summary>
public enum App
{
    Radarr,
    Sonarr
}

public sealed class KeyData
{
    public string Radarr { get; set; } = string.Empty;

    public string Sonarr { get; set; } = string.Empty;
}

/// <summary>
/// The API keys of Radarr and Sonarr. They are not in the plugin's settings, because Jellyfin hands those to the settings page in full.
/// From here a key only ever goes to the app it belongs to.
/// </summary>
public sealed class KeyStore : JsonFile<KeyData>
{
    private readonly string _file;

    public KeyStore(IApplicationPaths paths, ILogger<KeyStore> logger)
        : base(Path.Combine(paths.DataPath, "lastcall", "apps.json"), logger) => _file = Path.Combine(paths.DataPath, "lastcall", "apps.json");

    public string Get(App app) => app == App.Radarr ? Read().Radarr : Read().Sonarr;

    public void Set(App app, string key)
    {
        Change(data => app == App.Radarr ? data.Radarr = key : data.Sonarr = key);
        if (!OperatingSystem.IsWindows() && File.Exists(_file))
        {
            File.SetUnixFileMode(_file, UnixFileMode.UserRead | UnixFileMode.UserWrite);      // nobody but Jellyfin's own user
        }
    }
}
