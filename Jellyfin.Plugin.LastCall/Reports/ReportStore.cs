using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.LastCall.Arr;
using Jellyfin.Plugin.LastCall.Votes;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall.Reports;

/// <summary>What is wrong with a copy.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Reason>))]
public enum Reason
{
    Other,
    ThreeD,
    Wrong
}

/// <summary>Where a report stands.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Stage>))]
public enum Stage
{
    /// <summary>The admin has to look at it.</summary>
    Open,

    /// <summary>The file is deleted, and a new one is on its way.</summary>
    Replacing,

    /// <summary>A day has passed without a new one, so the admin has to look again.</summary>
    NotFound
}

/// <summary>How a report ended.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Ending>))]
public enum Ending
{
    Replaced,
    Fixed,
    Declined,
    Closed
}

/// <summary>
/// Everything about reported copies. The first level is always the number of the title at TMDB or TVDB and never Jellyfin's id,
/// because a new file can be a new title for Jellyfin, and the reporters should still hear what came of it.
/// </summary>
public sealed class ReportData
{
    public Dictionary<string, Report> Open { get; set; } = [];

    /// <summary>Gets or sets how reports ended, for those who made them. Each one is gone after a week.</summary>
    public Dictionary<string, Ended> Ended { get; set; } = [];

    /// <summary>Gets or sets the copies an admin keeps although someone reported them. Those users can't report the same copy again.</summary>
    public Dictionary<string, Refusal> Refused { get; set; } = [];

    /// <summary>Gets or sets which titles were replaced before. A second report then gets a hint.</summary>
    public Dictionary<string, DateTimeOffset> Replaced { get; set; } = [];
}

public sealed class Report
{
    public Guid Id { get; set; }

    /// <summary>Gets or sets the title in Jellyfin when it was reported. While its file is gone, Jellyfin doesn't know this id any more.</summary>
    public Guid ItemId { get; set; }

    public string Name { get; set; } = string.Empty;

    public int? Year { get; set; }

    /// <summary>Gets or sets Movie, Season or Episode.</summary>
    public string Type { get; set; } = string.Empty;

    public Reason Reason { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary>Gets or sets who was first, for the limit on open reports. Empty once they have taken it back.</summary>
    public Guid? StartedBy { get; set; }

    /// <summary>Gets or sets who reported it, with their notes. The names never leave the server. The notes go to an admin, without a name.</summary>
    public Dictionary<Guid, string> Users { get; set; } = [];

    public Stage Stage { get; set; }

    /// <summary>Gets or sets what Radarr or Sonarr says about the current file. Empty while neither could be asked.</summary>
    public Copy? Copy { get; set; }

    public Found? Found { get; set; }

    public Work? Work { get; set; }

    /// <summary>Gets or sets who could see the title when its file went. Afterwards Jellyfin can't be asked, and its name must not reach anyone else.</summary>
    public HashSet<Guid> Seers { get; set; } = [];
}

/// <summary>The current copy, as Radarr or Sonarr knows it.</summary>
public sealed class Copy
{
    /// <summary>Gets or sets a value indicating whether the app has this title with this file. If not, nothing is ever deleted.</summary>
    public bool Known { get; set; }

    /// <summary>Gets or sets the app's own number of the movie or the show.</summary>
    public int Title { get; set; }

    public int? Season { get; set; }

    public List<CopyFile> Files { get; set; } = [];

    /// <summary>Is it the same copy as the one the admin has seen?</summary>
    public bool IsSameAs(Copy other) => Known == other.Known && Title == other.Title && Files.Select(f => (f.Id, f.Name, f.Grab)).ToHashSet().SetEquals(other.Files.Select(f => (f.Id, f.Name, f.Grab)));
}

public sealed class CopyFile
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Release { get; set; } = string.Empty;

    public string? Quality { get; set; }

    public long Size { get; set; }

    /// <summary>Gets or sets the line of the history that says from which release it was downloaded. Empty for a file that was imported by hand, and then there is nothing to block.</summary>
    public int? Grab { get; set; }

    /// <summary>Gets or sets the app's numbers of the episodes in it.</summary>
    public List<int> Episodes { get; set; } = [];

    /// <summary>Gets or sets the numbers of those episodes in their season.</summary>
    public List<int> Numbers { get; set; } = [];
}

/// <summary>What a check for other copies found.</summary>
public sealed class Found
{
    public int All { get; set; }

    public int ThreeD { get; set; }
}

/// <summary>
/// The steps of a replacement, written down as they happen. After a stop in the middle the next look goes on where this one ended.
/// A file is only ever deleted right when an admin asks for it, never by going on later.
/// </summary>
public sealed class Work
{
    /// <summary>Gets or sets the files that were to go.</summary>
    public List<int> Files { get; set; } = [];

    /// <summary>Gets or sets the ones that are really gone.</summary>
    public List<int> Gone { get; set; } = [];

    /// <summary>Gets or sets the downloads to block.</summary>
    public List<int> Block { get; set; } = [];

    public List<int> Blocked { get; set; } = [];

    /// <summary>Gets or sets the episodes that need a new file.</summary>
    public List<int> Episodes { get; set; } = [];

    /// <summary>Gets or sets the last command the app had before a download was blocked. A newer search is one it started by itself.</summary>
    public int? Mark { get; set; }

    public bool Monitored { get; set; }

    public bool Searched { get; set; }

    public DateTimeOffset Since { get; set; }

    /// <summary>Gets or sets how many episodes of a season still have no file.</summary>
    public int Missing { get; set; }
}

public sealed class Ended
{
    public Guid Id { get; set; }

    public Guid ItemId { get; set; }

    public string Name { get; set; } = string.Empty;

    public int? Year { get; set; }

    public string Type { get; set; } = string.Empty;

    public Ending Ending { get; set; }

    public DateTimeOffset At { get; set; }

    public HashSet<Guid> Users { get; set; } = [];

    /// <summary>Gets or sets who has looked at it. For the others there is a dot.</summary>
    public HashSet<Guid> Seen { get; set; } = [];
}

public sealed class Refusal
{
    /// <summary>Gets or sets the name of the file. With another one it is another copy.</summary>
    public string File { get; set; } = string.Empty;

    public HashSet<Guid> Users { get; set; } = [];
}

/// <summary>The reports, and all that belongs to them.</summary>
public sealed class ReportStore(IApplicationPaths paths, ILogger<ReportStore> logger) : JsonFile<ReportData>(Path.Combine(paths.DataPath, "lastcall", "reports.json"), logger);
