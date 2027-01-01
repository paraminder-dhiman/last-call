using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Serialization;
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

    /// <summary>Gets or sets who wants to keep a title that is leaving.</summary>
    public Dictionary<Guid, Wish> Wishes { get; set; } = [];

    /// <summary>Gets or sets the titles an admin let go although someone wanted them, with the moment they came on the list. Those can't be asked for again until they have been off it.</summary>
    public Dictionary<Guid, DateTimeOffset> LetGo { get; set; } = [];

    /// <summary>Gets or sets the titles an admin took off the list to keep, with what that changed in Maintainerr.</summary>
    public Dictionary<Guid, Keeping> Kept { get; set; } = [];

    /// <summary>Gets or sets what became of a title, for those who asked for it, voted on it or wanted to keep it. Each one is gone after a week.</summary>
    public Dictionary<Guid, Decision> Decided { get; set; } = [];

    /// <summary>Gets or sets the users who want the icon in place of the home row.</summary>
    public HashSet<Guid> RowOff { get; set; } = [];
}

/// <summary>One open vote: who voted what. The names never leave the server, only the counts do.</summary>
public sealed class OpenVote
{
    public DateTimeOffset AskedAt { get; set; }

    /// <summary>Gets or sets who asked, for the limit on open asks. Empty once they have taken their vote back, and for asks from before there was a limit.</summary>
    public Guid? AskedBy { get; set; }

    /// <summary>Gets or sets each user's vote. True is remove, false is keep.</summary>
    public Dictionary<Guid, bool> Votes { get; set; } = [];
}

/// <summary>Who wants to keep a title, for one stay on the list. The names never leave the server, only the count does.</summary>
public sealed class Wish
{
    /// <summary>Gets or sets when the title came on the list. With another date it is another stay, and old wishes don't count for it.</summary>
    public DateTimeOffset Stay { get; set; }

    public HashSet<Guid> Users { get; set; } = [];
}

/// <summary>A title an admin keeps.</summary>
public sealed class Keeping
{
    public DateTimeOffset At { get; set; }

    /// <summary>Gets or sets a value indicating whether all of it worked. Until then it is a note of what was begun, so that nothing gets lost in a restart.</summary>
    public bool Done { get; set; }

    /// <summary>Gets or sets the exclusions Maintainerr had before. They are someone else's, and stay.</summary>
    public List<int> Had { get; set; } = [];

    /// <summary>Gets or sets the exclusions that were made for this. Only these are lifted again.</summary>
    public List<int> Made { get; set; } = [];
}

/// <summary>What an admin decided about a title, and who had a say in it. Each of them sees only the decision.</summary>
public sealed class Decision
{
    public Verdict Verdict { get; set; }

    public DateTimeOffset At { get; set; }

    public HashSet<Guid> Users { get; set; } = [];

    /// <summary>Gets or sets who has looked at it. For the others there is a dot.</summary>
    public HashSet<Guid> Seen { get; set; } = [];
}

/// <summary>What can come of an ask.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Verdict>))]
public enum Verdict
{
    /// <summary>A removal was approved.</summary>
    Approved,

    /// <summary>A removal was declined.</summary>
    Declined,

    /// <summary>It stays: an admin kept it, or took an approval back.</summary>
    Kept,

    /// <summary>Someone wanted to keep it, and it leaves anyway.</summary>
    LetGo
}

/// <summary>An approved title.</summary>
public sealed class Approval
{
    public int ListId { get; set; }

    public DateTimeOffset At { get; set; }
}

/// <summary>The votes, and all that belongs to them.</summary>
public sealed class VoteStore(IApplicationPaths paths, ILogger<VoteStore> logger) : JsonFile<VoteData>(Path.Combine(paths.DataPath, "lastcall", "votes.json"), logger);
