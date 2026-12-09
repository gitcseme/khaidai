using Khaidai.Core.Staff;

namespace Khaidai.Core.Ordering;

/// <summary>Where a Round is, as Guests and the Kitchen see it.</summary>
public enum RoundStatus
{
    /// <summary>It arrived; the Kitchen hasn't Accepted it yet.</summary>
    WaitingForKitchen,

    /// <summary>Accepted, with an ETA.</summary>
    Cooking,

    /// <summary>The Kitchen has finished it.</summary>
    Ready,

    /// <summary>Voided whole before it was Accepted: Guests see it removed by Staff.</summary>
    Voided,
}

public enum KitchenStepKind
{
    Accepted,
    EtaChanged,
    Ready,
}

/// <summary>
/// One thing the Kitchen did to a Round (Accept, an ETA change, Ready), recorded against who did it. An undone step
/// stays on the record, marked undone.
/// </summary>
public sealed record KitchenStep
{
    public KitchenStepKind Kind { get; set; }

    /// <summary>The ETA it gave, from when it was taken; null for Ready.</summary>
    public int? EtaMinutes { get; set; }

    public DateTimeOffset At { get; set; }

    public Guid StaffMemberId { get; set; }

    public string StaffName { get; set; } = "";

    public DateTimeOffset? UndoneAt { get; set; }

    public Guid? UndoneById { get; set; }
}

/// <summary>
/// A Staff member working the Kitchen queue: Kitchen, or a Manager or Owner covering it.
/// <paramref name="MayChangeLater"/> when their Roles allow <see cref="StaffPermission.ChangeRoundsLater"/>: they
/// undo a Round's steps after the Kitchen's undo time has run out.
/// </summary>
public sealed record KitchenHand(Guid StaffMemberId, string Name, bool MayChangeLater);

/// <summary>What a Kitchen screen may undo of a Round now: its last step, for so many seconds more (null: no limit).</summary>
public sealed record KitchenUndo(KitchenStepKind Step, int? SecondsLeft);

/// <summary>Why a whole Round, or an item, is Voided: the spec's fixed list.</summary>
public enum VoidReason
{
    SoldOut,
    GuestChangedMind,
    WrongItem,
    MistakenOrPrank,
    Other,
}

public static class VoidReasons
{
    private static readonly Refusal Unknown = Refusal.Invalid(
        "Pick a reason: Sold out, Guest changed mind, Wrong item, Mistaken or prank Round, or Other.");

    /// <summary>The reason a request names, spelled as the enum spells it; refused when it names none.</summary>
    public static Outcome<VoidReason> Parse(string? name) =>
        Enum.GetNames<VoidReason>().Contains(name) ? Enum.Parse<VoidReason>(name!) : Unknown;
}
