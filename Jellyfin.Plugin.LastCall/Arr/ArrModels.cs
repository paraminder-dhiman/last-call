using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.LastCall.Arr;

/// <summary>An answer of Radarr or Sonarr. Without <paramref name="Ok"/> nothing is known, which is never the same as an empty answer.</summary>
public sealed record ArrAnswer<T>(bool Ok, int Status, T? Value);

public sealed class StatusDto
{
    public string? AppName { get; set; }

    public string? Version { get; set; }
}

public sealed class MovieDto
{
    public int Id { get; set; }

    public int TmdbId { get; set; }
}

public sealed class SeriesDto
{
    public int Id { get; set; }

    public int TvdbId { get; set; }
}

public sealed class EpisodeDto
{
    public int Id { get; set; }

    public int SeasonNumber { get; set; }

    public int EpisodeNumber { get; set; }

    /// <summary>Gets or sets its file. 0 means that there is none.</summary>
    public int EpisodeFileId { get; set; }
}

/// <summary>A file of a movie or of one or more episodes.</summary>
public sealed class FileDto
{
    public int Id { get; set; }

    public string? Path { get; set; }

    public string? RelativePath { get; set; }

    public string? SceneName { get; set; }

    public long Size { get; set; }

    public QualityDto? Quality { get; set; }

    /// <summary>Gets the name of the file without its folders. Radarr and Jellyfin often see the same disk under different folders, but the name is the same.</summary>
    public string Name => NameOf(Path ?? RelativePath);

    public static string NameOf(string? path) => path is null ? string.Empty : path[(path.LastIndexOfAny(['/', '\\']) + 1)..];

    public static string StemOf(string? path)
    {
        var name = NameOf(path);
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }
}

public sealed class QualityDto
{
    public QualityNameDto? Quality { get; set; }
}

public sealed class QualityNameDto
{
    public string? Name { get; set; }
}

/// <summary>One line of the history of Radarr or Sonarr.</summary>
public sealed class EventDto
{
    public int Id { get; set; }

    public string? EventType { get; set; }

    public string? SourceTitle { get; set; }

    public string? DownloadId { get; set; }

    public DateTimeOffset Date { get; set; }

    public Dictionary<string, JsonElement>? Data { get; set; }

    public bool Is(string what) => string.Equals(EventType, what, StringComparison.OrdinalIgnoreCase);

    public string? Get(string name) => Data?.FirstOrDefault(d => string.Equals(d.Key, name, StringComparison.OrdinalIgnoreCase)).Value is { ValueKind: JsonValueKind.String or JsonValueKind.Number } value ? value.ToString() : null;
}

/// <summary>A release that a search found.</summary>
public sealed partial class ReleaseDto
{
    public string? Title { get; set; }

    public List<JsonElement>? Rejections { get; set; }

    /// <summary>Gets a value indicating whether the app would take it once the file is gone. What speaks against it only because there is a file now doesn't count.</summary>
    public bool IsUsable => Rejections is null || Rejections.All(r => Word(r).Contains("existing file", StringComparison.OrdinalIgnoreCase));

    /// <summary>Gets a value indicating whether its name says that it is in 3D.</summary>
    public bool IsThreeD => ThreeD().IsMatch(Title ?? string.Empty);

    private static string Word(JsonElement rejection) => rejection.ValueKind switch
    {
        JsonValueKind.String => rejection.GetString() ?? string.Empty,
        JsonValueKind.Object when rejection.TryGetProperty("reason", out var reason) => reason.ToString(),
        _ => string.Empty
    };

    [GeneratedRegex(@"(?<![A-Za-z0-9])(3D|H-?SBS|Half-?SBS|Full-?SBS|F-?SBS|SBS|H-?OU|Half-?OU|Full-?OU|H-?TAB|Half-?TAB|BD3D)(?![A-Za-z0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex ThreeD();
}

public sealed class CommandDto
{
    public int Id { get; set; }

    public string? Name { get; set; }

    public CommandBodyDto? Body { get; set; }
}

public sealed class CommandBodyDto
{
    public List<int>? MovieIds { get; set; }

    public List<int>? EpisodeIds { get; set; }

    public int? SeriesId { get; set; }

    public int? SeasonNumber { get; set; }
}

public sealed class DownloadConfigDto
{
    public bool AutoRedownloadFailed { get; set; }
}
