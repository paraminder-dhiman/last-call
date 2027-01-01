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

    /// <summary>Gets or sets the title's id in Jellyfin, where <see cref="Id"/> is the one of a report.</summary>
    public Guid? ItemId { get; set; }

    /// <summary>Gets or sets a value indicating whether Jellyfin doesn't have it at the moment, so there is no page to link to.</summary>
    public bool Gone { get; set; }
}

/// <summary>A reported copy. What only an admin may know is left empty for everyone else.</summary>
public class ProblemDto : TitleDto
{
    /// <summary>Gets or sets where it stands: Open, Replacing or NotFound. Only an admin hears of the last one.</summary>
    public string Stage { get; set; } = string.Empty;

    /// <summary>Gets or sets what is wrong: ThreeD, Wrong or Other.</summary>
    public string Reason { get; set; } = string.Empty;

    public bool Mine { get; set; }

    public bool CanJoin { get; set; }

    /// <summary>Gets or sets how many reported it. For an admin, as is everything after this.</summary>
    public int? Count { get; set; }

    public List<string> Notes { get; } = [];

    public string? Release { get; set; }

    public string? Quality { get; set; }

    public long? Size { get; set; }

    public int? Episodes { get; set; }

    /// <summary>Gets or sets from how many downloads a season came.</summary>
    public int? Downloads { get; set; }

    /// <summary>Gets the numbers of the episodes, when one file holds more than one. Then all of them go.</summary>
    public List<int> Twin { get; } = [];

    /// <summary>Gets or sets a value indicating whether nothing of it can be blocked, because it was imported by hand.</summary>
    public bool ByHand { get; set; }

    /// <summary>Gets or sets a value indicating whether that is so for a part of a season.</summary>
    public bool PartlyByHand { get; set; }

    /// <summary>Gets or sets a value indicating whether it was replaced before.</summary>
    public bool Again { get; set; }

    /// <summary>Gets or sets how long a new copy is being waited for.</summary>
    public int? Hours { get; set; }

    /// <summary>Gets or sets how many episodes still have no new file.</summary>
    public int? Missing { get; set; }

    /// <summary>Gets or sets how many files could not be deleted.</summary>
    public int? Stuck { get; set; }

    public OthersDto? Others { get; set; }

    /// <summary>Gets or sets a value indicating whether Radarr or Sonarr doesn't know this title with this file. Then it can't be replaced from here.</summary>
    public bool Unknown { get; set; }
}

/// <summary>How many other copies there are, and how many of those say that they are in 3D.</summary>
public class OthersDto
{
    public int All { get; set; }

    public int ThreeD { get; set; }
}

/// <summary>A report, as the page of its title shows it.</summary>
public class ReportDto
{
    public Guid Id { get; set; }

    /// <summary>Gets or sets what was reported. On the page of an episode this can be its whole season.</summary>
    public string Type { get; set; } = string.Empty;

    public string Stage { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    public bool Mine { get; set; }

    public bool CanJoin { get; set; }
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
    /// <summary>Gets or sets the decision: Approved, Declined, Kept or LetGo. For a report: Replaced, Fixed, Declined or Closed.</summary>
    public string Verdict { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether this is about a report and not about a vote.</summary>
    public bool Report { get; set; }

    /// <summary>Gets or sets a value indicating whether this user hasn't seen it yet.</summary>
    public bool New { get; set; }

    public int? Days { get; set; }

    public DateTime? Date { get; set; }
}

public class StateDto
{
    public bool Admin { get; set; }

    public bool Row { get; set; }

    /// <summary>Gets or sets a value indicating whether users can report a problem.</summary>
    public bool Reports { get; set; }

    public List<ProblemDto> Problems { get; } = [];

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

    public ReportDto? Report { get; set; }

    public bool CanReport { get; set; }

    /// <summary>Gets or sets how many reports this user may have open, once they have that many.</summary>
    public int? ReportsFull { get; set; }

    /// <summary>Gets or sets a value indicating whether this user reported this very copy before, and the admin keeps it.</summary>
    public bool ReportedBefore { get; set; }

    /// <summary>Gets or sets how many episodes a report of this season is about.</summary>
    public int? Episodes { get; set; }

    /// <summary>Gets or sets how this user's last report of it ended.</summary>
    public string? Ended { get; set; }
}

/// <summary>What the page sends to report a copy.</summary>
public class ReportBody
{
    public string Reason { get; set; } = string.Empty;

    public string? Note { get; set; }
}

/// <summary>Which tab of the window this user has looked at.</summary>
public class SeenBody
{
    public string Tab { get; set; } = string.Empty;
}

/// <summary>New API keys from the settings page. An empty one changes nothing.</summary>
public class AppsBody
{
    public string? Radarr { get; set; }

    public string? Sonarr { get; set; }
}

/// <summary>Which of the two apps have a key. The keys themselves are never sent.</summary>
public class AppsDto
{
    public bool Radarr { get; set; }

    public bool Sonarr { get; set; }
}

/// <summary>What the Test buttons of Radarr and Sonarr send. Without a key, the saved one is tried.</summary>
public class AppTestBody
{
    public string? Address { get; set; }

    public string? Key { get; set; }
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

/// <summary>How a test ended, for the settings page.</summary>
public class TestedDto
{
    public bool Ok { get; set; }

    public string? Problem { get; set; }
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
