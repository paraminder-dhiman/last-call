using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Jellyfin.Plugin.LastCall.Web;

/// <summary>
/// The script and the styles that travel inside the plugin.
/// </summary>
public static class PageFiles
{
    private static readonly Dictionary<string, (byte[] Content, string Type)> _files = new(StringComparer.Ordinal)
    {
        ["lastcall.js"] = (Read("lastcall.js"), "text/javascript; charset=utf-8"),
        ["lastcall.css"] = (Read("lastcall.css"), "text/css; charset=utf-8")
    };

    /// <summary>Gets a short mark that changes whenever one of the files does.</summary>
    public static string Version { get; } = Convert.ToHexStringLower(SHA256.HashData(_files.Values.SelectMany(f => f.Content).ToArray()))[..12];

    public static (byte[] Content, string Type)? Find(string name) => _files.TryGetValue(name, out var file) ? file : null;

    private static byte[] Read(string name)
    {
        using var stream = typeof(PageFiles).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException(name + " is missing from the plugin.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
