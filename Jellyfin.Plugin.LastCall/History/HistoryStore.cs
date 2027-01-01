using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.LastCall.Votes;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall.History;

/// <summary>What happened to a title.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Happening>))]
public enum Happening
{
    Left,
    Approved,
    Declined,
    Undone,
    Kept,
    Replaced,
    Fixed,
    ReportDeclined,
    ReportClosed
}

/// <summary>One line of the log. It never says who asked, voted or decided.</summary>
public sealed class LogLine
{
    public DateTimeOffset At { get; set; }

    public Happening What { get; set; }

    public string Name { get; set; } = string.Empty;

    public int? Year { get; set; }

    /// <summary>Gets or sets the bytes it freed, if they are known. Only for a title that left.</summary>
    public long? Size { get; set; }

    /// <summary>Gets or sets a value indicating whether a vote put it on the list. Otherwise it was one of Maintainerr's rules. Only for a title that left.</summary>
    public bool? ByVote { get; set; }

    /// <summary>Gets or sets Movie, Season or Episode. Only for a report.</summary>
    public string? Type { get; set; }

    /// <summary>Gets or sets what was wrong. Only for a report.</summary>
    public string? Reason { get; set; }
}

/// <summary>A title on a Leaving soon list, as it was when it was last seen. Once it is gone, Jellyfin can't be asked any more.</summary>
public sealed class Seen
{
    public string Name { get; set; } = string.Empty;

    public int? Year { get; set; }

    public string Type { get; set; } = string.Empty;

    public long? Size { get; set; }

    public string? Path { get; set; }

    /// <summary>Gets or sets the folder of the library it is in. If that is missing or empty, the disk is away and not the title.</summary>
    public string? Root { get; set; }

    /// <summary>Gets or sets its numbers at TMDB and the like. A better copy of the same movie is another item in Jellyfin, but it has the same numbers.</summary>
    public Dictionary<string, string> Numbers { get; set; } = [];

    public bool ByVote { get; set; }

    public DateTimeOffset? LeavesAt { get; set; }

    /// <summary>Gets or sets when it was found to be off the list, while it was still in Jellyfin.</summary>
    public DateTimeOffset? OffSince { get; set; }

    /// <summary>Gets or sets when it was first found to be gone. It counts once it is still gone some time later.</summary>
    public DateTimeOffset? GoneSince { get; set; }

    /// <summary>The same title with another note on when it was missed.</summary>
    public Seen With(DateTimeOffset? off = null, DateTimeOffset? gone = null)
    {
        var copy = (Seen)MemberwiseClone();
        copy.OffSince = off ?? OffSince;
        copy.GoneSince = gone;
        return copy;
    }
}

/// <summary>What a message to Discord is about.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<News>))]
public enum News
{
    Asked,
    Soon,
    Left,
    Reported,
    Replaced
}

/// <summary>A line that waits to be sent.</summary>
public sealed class Waiting
{
    public News About { get; set; }

    public Guid Id { get; set; }

    public DateTimeOffset At { get; set; }

    public string Name { get; set; } = string.Empty;

    public int? Year { get; set; }

    public bool IsShow { get; set; }

    public long? Size { get; set; }

    public DateTimeOffset? LeavesAt { get; set; }

    /// <summary>Gets or sets a value indicating whether it is on its way. When Jellyfin stops at that moment, it counts as sent, because twice is worse than never.</summary>
    public bool Sending { get; set; }
}

public sealed class HistoryData
{
    /// <summary>Gets or sets the log, oldest first.</summary>
    public List<LogLine> Log { get; set; } = [];

    /// <summary>Gets or sets how many titles have left. This goes on counting when old lines drop out of the log.</summary>
    public int LeftCount { get; set; }

    public long LeftBytes { get; set; }

    public Dictionary<Guid, Seen> Seen { get; set; } = [];

    /// <summary>Gets or sets the titles that were announced as leaving within three days, with the moment they came on the list.</summary>
    public Dictionary<Guid, DateTimeOffset> Announced { get; set; } = [];

    public List<Waiting> Outbox { get; set; } = [];
}

/// <summary>The log of what left and what was decided, and what the plugin needs to notice it.</summary>
public sealed class HistoryStore(IApplicationPaths paths, ILogger<HistoryStore> logger) : JsonFile<HistoryData>(Path.Combine(paths.DataPath, "lastcall", "history.json"), logger)
{
    /// <summary>The most lines the log keeps.</summary>
    public const int Most = 1000;

    private const int MostWaiting = 200;
    private readonly ILogger _logger = logger;

    /// <summary>Notes a decision. A log that can't be written never gets in the way of one.</summary>
    public void Note(Happening what, BaseItem item) => Safely(data => Add(data, new LogLine { At = DateTimeOffset.UtcNow, What = what, Name = NameOf(item), Year = item.ProductionYear }));

    /// <summary>Notes how a report ended.</summary>
    public void Write(LogLine line) => Safely(data => Add(data, line));

    /// <summary>Puts a line in the outbox.</summary>
    public void Announce(Waiting line) => Safely(data => Queue(data, line));

    /// <summary>Puts a title in the outbox.</summary>
    public void Announce(News about, BaseItem item) => Safely(data => Queue(data, new Waiting { About = about, Id = item.Id, At = DateTimeOffset.UtcNow, Name = NameOf(item), Year = item.ProductionYear, IsShow = item is Series }));

    /// <summary>Empties the log and its totals. What is on a list now is still remembered.</summary>
    public void Clear() => Change(data =>
    {
        data.LeftCount = 0;
        data.LeftBytes = 0;
        data.Log.Clear();
        return true;
    });

    public static void Add(HistoryData data, LogLine line)
    {
        data.Log.Add(line);
        if (data.Log.Count > Most)
        {
            data.Log.RemoveRange(0, data.Log.Count - Most);
        }
    }

    public static void Queue(HistoryData data, Waiting line)
    {
        if (data.Outbox.Count < MostWaiting && !data.Outbox.Any(w => w.About == line.About && w.Id == line.Id))
        {
            data.Outbox.Add(line);
        }
    }

    /// <summary>A season or an episode says little without the name of its show.</summary>
    public static string NameOf(BaseItem item) => item switch
    {
        Season { Series: { } show } => show.Name + " · " + item.Name,
        Episode { Series: { } show } => show.Name + " · " + item.Name,
        _ => item.Name ?? string.Empty
    };

    private void Safely(Action<HistoryData> change)
    {
        try
        {
            Change(data =>
            {
                change(data);
                return true;
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Last Call could not write its history.");
        }
    }
}
