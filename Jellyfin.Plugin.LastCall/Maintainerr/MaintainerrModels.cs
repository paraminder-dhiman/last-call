using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.LastCall.Maintainerr;

/// <summary>What Maintainerr's overlay-data answer holds. Only the fields this plugin needs.</summary>
internal sealed class CollectionDto
{
    public int Id { get; set; }

    public string? Title { get; set; }

    public string? LibraryId { get; set; }

    public string? Type { get; set; }

    public bool IsActive { get; set; } = true;

    public int? ArrAction { get; set; }

    public int? DeleteAfterDays { get; set; }

    public List<MediaDto>? Media { get; set; }
}

internal sealed class MediaDto
{
    public string? MediaServerId { get; set; }

    public DateTimeOffset? AddDate { get; set; }

    public bool? IsManual { get; set; }

    public bool? IncludedByRule { get; set; }

    public string? ManualMembershipSource { get; set; }
}

/// <summary>One of Maintainerr's exclusions: a title that a rule, or every rule, leaves alone.</summary>
internal sealed class ExclusionDto
{
    public int Id { get; set; }
}

/// <summary>Maintainerr answers 201 for some things that did not work. Only a code of 1 means that it did.</summary>
internal sealed class StatusDto
{
    public int Code { get; set; }

    public string? Result { get; set; }
}

/// <summary>What came of asking for an exclusion. A list without rules needs none, because nothing puts a title back on it.</summary>
public enum Excluded
{
    Yes,
    NoRules,
    No
}

/// <summary>One Leaving soon list. <paramref name="Days"/> is empty while the list deletes nothing, because then there is no date to show.</summary>
public sealed record LeavingList(int Id, string Title, Guid LibraryId, string Type, int? Days, IReadOnlyList<LeavingEntry> Entries);

/// <summary>One title on a list, and when it leaves, if that is known.</summary>
public sealed record LeavingEntry(Guid ItemId, DateTimeOffset AddedAt, DateTimeOffset? LeavesAt);

/// <summary>What came of asking Maintainerr. <paramref name="Problem"/> is written for an admin and is only shown to one.</summary>
public sealed record ListsAnswer(bool Ok, IReadOnlyList<LeavingList> Lists, IReadOnlyList<string> OtherLists, string? Problem)
{
    public static ListsAnswer Failed(string problem) => new(false, [], [], problem);
}
