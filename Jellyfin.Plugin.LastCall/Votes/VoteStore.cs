using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall.Votes;

/// <summary>Everything the plugin remembers. The first level is always the title's id.</summary>
public sealed class VoteData
{
    /// <summary>Gets or sets the open votes.</summary>
    public Dictionary<Guid, OpenVote> Open { get; set; } = [];

    /// <summary>Gets or sets when a removal was declined, for the wait before it can be asked for again.</summary>
    public Dictionary<Guid, DateTimeOffset> Declined { get; set; } = [];

    /// <summary>Gets or sets what an admin approved and on which list it went, so that it can be taken back.</summary>
    public Dictionary<Guid, Approval> Approved { get; set; } = [];

    /// <summary>Gets or sets the users who want the icon in place of the home row.</summary>
    public HashSet<Guid> RowOff { get; set; } = [];
}

/// <summary>One open vote: who voted what. The names never leave the server, only the counts do.</summary>
public sealed class OpenVote
{
    public DateTimeOffset AskedAt { get; set; }

    /// <summary>Gets or sets each user's vote. True is remove, false is keep.</summary>
    public Dictionary<Guid, bool> Votes { get; set; } = [];
}

/// <summary>An approved title.</summary>
public sealed class Approval
{
    public int ListId { get; set; }

    public DateTimeOffset At { get; set; }
}

/// <summary>
/// Keeps the votes in one small file in Jellyfin's data folder, outside the plugin's own folder, so updates and restarts leave it alone.
/// </summary>
public sealed class VoteStore(IApplicationPaths paths, ILogger<VoteStore> logger)
{
    private static readonly JsonSerializerOptions _json = new() { WriteIndented = true };
    private readonly string _file = Path.Combine(paths.DataPath, "lastcall", "votes.json");
    private readonly Lock _lock = new();
    private VoteData? _data;

    /// <summary>What is stored now. Read it, never change it.</summary>
    public VoteData Read()
    {
        lock (_lock)
        {
            return _data ??= Load();
        }
    }

    /// <summary>Changes a copy, writes it, and only then uses it. If the disk is full, nothing has changed.</summary>
    public T Change<T>(Func<VoteData, T> change)
    {
        lock (_lock)
        {
            var copy = JsonSerializer.Deserialize<VoteData>(JsonSerializer.SerializeToUtf8Bytes(Read()))!;
            var result = change(copy);
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var fresh = _file + ".new";
            File.WriteAllBytes(fresh, JsonSerializer.SerializeToUtf8Bytes(copy, _json));
            File.Move(fresh, _file, true);
            _data = copy;
            return result;
        }
    }

    private VoteData Load()
    {
        if (!File.Exists(_file))
        {
            return new VoteData();
        }

        try
        {
            return JsonSerializer.Deserialize<VoteData>(File.ReadAllBytes(_file)) ?? new VoteData();
        }
        catch (JsonException e)
        {
            // Never write over a file that can't be read. Someone may still save the votes in it.
            var aside = _file + ".broken-" + DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);
            File.Move(_file, aside, true);
            logger.LogError(e, "Last Call could not read its votes. The file is kept as {File} and voting starts empty.", aside);
            return new VoteData();
        }
    }
}
