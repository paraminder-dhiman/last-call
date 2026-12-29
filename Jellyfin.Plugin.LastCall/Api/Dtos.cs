using System;
using System.Collections.Generic;
using Jellyfin.Plugin.LastCall.History;

namespace Jellyfin.Plugin.LastCall.Api;

/// <summary>A title, as a card needs it.</summary>
public class TitleDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public int? Year { get; set; }

    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets how many seasons a show has here, where a vote is about the whole show. Specials aren't counted.</summary>
    public int? Seasons { get; set; }

    /// <summary>Gets or sets whose picture to show, when it isn't the title's own. A season without a picture shows the one of its show.</summary>
    public Guid? ImageId { get; set; }

    public string? ImageTag { get; set; }
}

/// <summary>When a title leaves, and who would like to keep it. Only a count, never who.</summary>
public interface IWhen
{
    int? Days { get; set; }

    DateTime? Date { get; set; }

    /// <summary>Gets or sets a value indicating whether this user has started it and not finished it.</summary>
    bool Unfinished { get; set; }

    /// <summary>Gets or sets how many want to keep it.</summary>
    int Wishes { get; set; }

    /// <summary>Gets or sets a value indicating whether this user is one of them.</summary>
    bool Mine { get; set; }

    /// <summary>Gets or sets a value indicating whether this user can ask to keep it. Not after an admin has let it go.</summary>
    bool CanWish { get; set; }
}

public class LeavingDto : TitleDto, IWhen
{
    public int? Days { get; set; }

    public DateTime? Date { get; set; }

    public bool Unfinished { get; set; }

    public int Wishes { get; set; }

    public bool Mine { get; set; }

    public bool CanWish { get; set; }

    /// <summary>Gets or sets a value indicating whether an admin can take it off the list here. Always false for everyone else.</summary>
    public bool Undo { get; set; }
}

/// <summary>The counts of a vote. Who voted what stays on the server.</summary>
public interface ITally
{
    int Remove { get; set; }

    int Keep { get; set; }

    string? Mine { get; set; }

    bool Favorite { get; set; }
}

public class TallyDto : ITally
{
    public int Remove { get; set; }

    public int Keep { get; set; }

    public string? Mine { get; set; }

    public bool Favorite { get; set; }
}

public class VoteDto : TitleDto, ITally
{
    public int Remove { get; set; }

    public int Keep { get; set; }

    public string? Mine { get; set; }

    public bool Favorite { get; set; }
}

/// <summary>What became of a title.</summary>
public class DecidedDto : TitleDto
{
    /// <summary>Gets or sets the decision: Approved, Declined, Kept or LetGo.</summary>
    public string Verdict { get; set; } = string.Empty;

    public int? Days { get; set; }

    public DateTime? Date { get; set; }
}

public class StateDto
{
    public bool Admin { get; set; }

    public bool Row { get; set; }

    public List<LeavingDto> Leaving { get; } = [];

    public List<VoteDto> Votes { get; } = [];

    /// <summary>Gets what became of the titles this user had a say in, for a week.</summary>
    public List<DecidedDto> Decided { get; } = [];

    /// <summary>Gets the titles an admin took off the list to keep. Always empty for everyone else.</summary>
    public List<TitleDto> Kept { get; } = [];
}

public class WhenDto : IWhen
{
    public int? Days { get; set; }

    public DateTime? Date { get; set; }

    public bool Unfinished { get; set; }

    public int Wishes { get; set; }

    public bool Mine { get; set; }

    public bool CanWish { get; set; }
}

public class ItemDto
{
    public string Name { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public int? Seasons { get; set; }

    public WhenDto? Leaving { get; set; }

    public TallyDto? Vote { get; set; }

    public bool CanAsk { get; set; }

    /// <summary>Gets or sets how many asks this user may have open, once they have that many. Then they can't ask for another one.</summary>
    public int? AsksFull { get; set; }

    public bool Favorite { get; set; }
}

/// <summary>What the page sends for a vote.</summary>
public class VoteBody
{
    public string Vote { get; set; } = string.Empty;
}

/// <summary>What the page sends for the home row switch.</summary>
public class MeBody
{
    public bool Row { get; set; }
}

/// <summary>What the Test button sends. The address may not be saved yet.</summary>
public class TestBody
{
    public string Address { get; set; } = string.Empty;

    public string ListNames { get; set; } = string.Empty;
}

/// <summary>What the Test button for Discord sends. The address may not be saved yet.</summary>
public class DiscordBody
{
    public string Address { get; set; } = string.Empty;
}

public class DiscordDto
{
    public bool Ok { get; set; }

    public string? Problem { get; set; }
}

/// <summary>The log on the settings page, newest first. For admins only.</summary>
public class HistoryDto
{
    public int LeftCount { get; set; }

    public long LeftBytes { get; set; }

    public List<LogLine> Lines { get; } = [];
}

/// <summary>What the settings page shows. For admins only.</summary>
public class CheckDto
{
    public bool Ok { get; set; }

    public string? Problem { get; set; }

    public List<string> Lists { get; } = [];

    public List<string> OtherLists { get; } = [];
}

public class PageStatusDto
{
    /// <summary>Gets or sets what went wrong with the last message to Discord.</summary>
    public string? DiscordProblem { get; set; }

    public bool Ready { get; set; }

    public string? Problem { get; set; }
}
