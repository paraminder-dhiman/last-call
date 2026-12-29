using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.LastCall.Api;

/// <summary>A title, as a card needs it.</summary>
public class TitleDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public int? Year { get; set; }

    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets whose picture to show, when it isn't the title's own. A season without a picture shows the one of its show.</summary>
    public Guid? ImageId { get; set; }

    public string? ImageTag { get; set; }
}

public class LeavingDto : TitleDto
{
    public int? Days { get; set; }

    public DateTime? Date { get; set; }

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

public class StateDto
{
    public bool Admin { get; set; }

    public bool Row { get; set; }

    public List<LeavingDto> Leaving { get; } = [];

    public List<VoteDto> Votes { get; } = [];
}

public class WhenDto
{
    public int? Days { get; set; }

    public DateTime? Date { get; set; }
}

public class ItemDto
{
    public string Name { get; set; } = string.Empty;

    public WhenDto? Leaving { get; set; }

    public TallyDto? Vote { get; set; }

    public bool CanAsk { get; set; }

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
    public bool Ready { get; set; }

    public string? Problem { get; set; }
}
