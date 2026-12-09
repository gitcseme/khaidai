using Khaidai.Core.Menu;
using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>One submission of picks to the kitchen. Its id comes from the phone, so a retry can't duplicate it.</summary>
public sealed class Round : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid OrderId { get; set; }

    /// <summary>The phone that sent it; null when Staff sent it for the Guests.</summary>
    public string? DeviceToken { get; set; }

    /// <summary>The display name of the Guest who sent it, as it was when it arrived.</summary>
    public string? GuestName { get; set; }

    /// <summary>The Staff member who sent it for Guests without a phone; null when a Guest's phone sent it.</summary>
    public Guid? SentByStaffId { get; set; }

    /// <summary>That Staff member's name when they sent it.</summary>
    public string? SentByStaffName { get; set; }

    /// <summary>Whether Staff sent it for the Guests: phones show it "by Staff".</summary>
    public bool ByStaff => SentByStaffId is not null;

    /// <summary>Who sent it: the Guest's display name, or the Staff member's name.</summary>
    public string SenderName => (ByStaff ? SentByStaffName : GuestName) ?? "";

    public DateTimeOffset SentAt { get; set; }

    public List<RoundLine> Lines { get; set; } = [];

    /// <summary>
    /// When the server raised it on Manager screens, because the Kitchen hadn't Accepted it within the escalation
    /// time. It stays raised only while it still waits for the Kitchen.
    /// </summary>
    public DateTimeOffset? EscalatedAt { get; set; }

    /// <summary>The ETAs the Kitchen may give, in minutes.</summary>
    public static readonly IReadOnlyList<int> EtaPresets = [10, 15, 20, 30, 45];

    private static readonly Refusal NotAPreset =
        Refusal.Invalid($"An ETA is {string.Join(", ", EtaPresets.SkipLast(1))} or {EtaPresets[^1]} minutes.");

    private static Refusal? WhyNotAPreset(int etaMinutes) => EtaPresets.Contains(etaMinutes) ? null : NotAPreset;

    /// <summary>What the Kitchen did to it, oldest first, undone steps included.</summary>
    public List<KitchenStep> Steps { get; set; } = [];

    private IEnumerable<KitchenStep> LiveSteps => Steps.Where(s => s.UndoneAt is null);

    /// <summary>When Staff Voided the whole Round; null while it stands.</summary>
    public DateTimeOffset? VoidedAt { get; set; }

    public VoidReason? VoidReason { get; set; }

    public Guid? VoidedById { get; set; }

    /// <summary>The Staff member's name when they Voided it.</summary>
    public string? VoidedByName { get; set; }

    public RoundStatus Status =>
        VoidedAt is not null ? RoundStatus.Voided
        : LiveSteps.LastOrDefault()?.Kind switch
        {
            null => RoundStatus.WaitingForKitchen,
            KitchenStepKind.Ready => RoundStatus.Ready,
            _ => RoundStatus.Cooking,
        };

    /// <summary>The step whose ETA counts down now; null unless Cooking.</summary>
    private KitchenStep? EtaStep => Status == RoundStatus.Cooking ? LiveSteps.Last(s => s.EtaMinutes is not null) : null;

    /// <summary>While Cooking, the ETA last given.</summary>
    public int? EtaMinutes => EtaStep?.EtaMinutes;

    /// <summary>While Cooking, how many seconds are left of the ETA at <paramref name="now"/>; below 0 when late.</summary>
    public int? ReadyInSeconds(DateTimeOffset now) =>
        EtaStep is { } step
            ? (int)Math.Ceiling((step.At + TimeSpan.FromMinutes(step.EtaMinutes!.Value) - now).TotalSeconds)
            : null;

    /// <summary>The Kitchen takes on the Round, giving an ETA from the presets.</summary>
    public Refusal? Accept(int etaMinutes, KitchenHand by, DateTimeOffset now)
    {
        if (WhyNotAPreset(etaMinutes) is { } notAPreset)
        {
            return notAPreset;
        }

        switch (Status)
        {
            case RoundStatus.Voided:
                return Voided;
            case not RoundStatus.WaitingForKitchen:
                return Refusal.Conflict("This Round was Accepted already.");
        }

        AddStep(KitchenStepKind.Accepted, etaMinutes, by, now);

        return null;
    }

    /// <summary>The Kitchen gives a cooking Round a new ETA, counted from now.</summary>
    public Refusal? ChangeEta(int etaMinutes, KitchenHand by, DateTimeOffset now)
    {
        if (WhyNotAPreset(etaMinutes) is { } notAPreset)
        {
            return notAPreset;
        }

        if (WhyNotCooking() is { } notCooking)
        {
            return notCooking;
        }

        AddStep(KitchenStepKind.EtaChanged, etaMinutes, by, now);

        return null;
    }

    /// <summary>The Kitchen has finished a cooking Round.</summary>
    public Refusal? MarkReady(KitchenHand by, DateTimeOffset now)
    {
        if (WhyNotCooking() is { } notCooking)
        {
            return notCooking;
        }

        AddStep(KitchenStepKind.Ready, etaMinutes: null, by, now);

        return null;
    }

    /// <summary>How long the Kitchen may undo its last step; after that only a Manager changes it.</summary>
    public static readonly TimeSpan UndoTime = TimeSpan.FromSeconds(10);

    /// <summary>What <paramref name="by"/> may undo now: the last step, for so many seconds more; null when nothing.</summary>
    public KitchenUndo? UndoFor(KitchenHand by, DateTimeOffset now)
    {
        if (LiveSteps.LastOrDefault() is not { } last)
        {
            return null;
        }

        if (by.MayChangeLater)
        {
            return new KitchenUndo(last.Kind, SecondsLeft: null);
        }

        var left = last.At + UndoTime - now;

        return left > TimeSpan.Zero ? new KitchenUndo(last.Kind, (int)Math.Ceiling(left.TotalSeconds)) : null;
    }

    /// <summary>Takes back the last step: within the undo time for the Kitchen, at any time for a Manager.</summary>
    public Refusal? Undo(KitchenHand by, DateTimeOffset now)
    {
        if (LiveSteps.LastOrDefault() is null)
        {
            return Refusal.Conflict("There is nothing to undo.");
        }

        if (UndoFor(by, now) is null)
        {
            return Refusal.NotAllowed("It's too late to undo. Ask a Manager.");
        }

        var last = Steps.FindLastIndex(s => s.UndoneAt is null);
        Steps =
        [
            .. Steps.Select((step, i) => i == last ? step with { UndoneAt = now, UndoneById = by.StaffMemberId } : step),
        ];

        return null;
    }

    /// <summary>
    /// Staff take the whole Round off the Order before the Kitchen Accepts it, such as a prank Round; Guests see it
    /// removed by Staff, and it never counts toward the Bill.
    /// </summary>
    public Refusal? Void(VoidReason reason, KitchenHand by, DateTimeOffset now)
    {
        switch (Status)
        {
            case RoundStatus.Voided:
                return Voided;
            case not RoundStatus.WaitingForKitchen:
                return Refusal.Conflict("A whole Round is Voided only before it is Accepted.");
        }

        VoidedAt = now;
        VoidReason = reason;
        VoidedById = by.StaffMemberId;
        VoidedByName = by.Name;

        return null;
    }

    /// <summary>
    /// Staff take one item off the Order, at any status until the Bill is paid; it stays on the Round, crossed out
    /// for Guests as removed by Staff, and never counts toward the Bill. A sent Round is never edited otherwise.
    /// </summary>
    public Refusal? VoidItem(Guid lineId, VoidReason reason, StaffHand by, DateTimeOffset now)
    {
        if (Status == RoundStatus.Voided)
        {
            return Voided;
        }

        if (Lines.SingleOrDefault(l => l.Id == lineId) is not { } line)
        {
            return Refusal.NotFound();
        }

        return line.Void(reason, by, now);
    }

    private static readonly Refusal Voided = Refusal.Conflict("This Round was Voided.");

    private Refusal? WhyNotCooking() => Status switch
    {
        RoundStatus.Cooking => null,
        RoundStatus.WaitingForKitchen => Refusal.Conflict("Accept this Round first."),
        RoundStatus.Ready => Refusal.Conflict("This Round is Ready already."),
        _ => Voided,
    };

    // Steps is stored as one JSON column; EF Core sees a change to it by a new list, so steps are never changed in
    // place: adding or undoing one builds the list anew.
    private void AddStep(KitchenStepKind kind, int? etaMinutes, KitchenHand by, DateTimeOffset now) =>
        Steps =
        [
            .. Steps,
            new KitchenStep
            {
                Kind = kind,
                EtaMinutes = etaMinutes,
                At = now,
                StaffMemberId = by.StaffMemberId,
                StaffName = by.Name,
            },
        ];
}

/// <summary>
/// A sent line. Its name, unit price (the Menu Item's plus its Options'), Options and note are frozen when the
/// Round arrives; later Menu edits never change them.
/// </summary>
public sealed class RoundLine : Entity, IRestaurantOwned
{
    public const int MaxNoteLength = 100;

    public Guid RestaurantId { get; set; }

    public Guid RoundId { get; set; }

    public int Position { get; set; }

    public Guid MenuItemId { get; set; }

    /// <summary>Missing when the Menu Item had no English name.</summary>
    public string? NameEn { get; set; }

    public string? NameBn { get; set; }

    /// <summary>The frozen name in both languages, read like any other Menu text.</summary>
    public Bilingual Name => new(NameEn, NameBn);

    /// <summary>The Menu Item's price with what its Options added, when the Round arrived.</summary>
    public long UnitPricePoisha { get; set; }

    public int Quantity { get; set; }

    /// <summary>The Guest's note for the Kitchen, such as "less oil"; null when there is none.</summary>
    public string? Note { get; set; }

    /// <summary>The Options picked, in Menu order, as they were when the Round arrived.</summary>
    public List<RoundLineOption> Options { get; set; } = [];

    /// <summary>When Staff Voided this item; null while it stands. A Voided item counts toward nothing.</summary>
    public DateTimeOffset? VoidedAt { get; set; }

    public VoidReason? VoidReason { get; set; }

    public Guid? VoidedById { get; set; }

    /// <summary>The Staff member's name when they Voided it.</summary>
    public string? VoidedByName { get; set; }

    public bool Voided => VoidedAt is not null;

    internal Refusal? Void(VoidReason reason, StaffHand by, DateTimeOffset now)
    {
        if (Voided)
        {
            return Refusal.Conflict("This item was Voided already.");
        }

        VoidedAt = now;
        VoidReason = reason;
        VoidedById = by.StaffMemberId;
        VoidedByName = by.Name;

        return null;
    }
}

/// <summary>An Option picked on a sent line, frozen: removing or renaming the Option later changes nothing here.</summary>
public sealed class RoundLineOption : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid RoundLineId { get; set; }

    public int Position { get; set; }

    /// <summary>The Option it was; not a reference, as the Option may be gone.</summary>
    public Guid OptionId { get; set; }

    public string? NameEn { get; set; }

    public string? NameBn { get; set; }

    public Bilingual Name => new(NameEn, NameBn);

    public long PriceAdditionPoisha { get; set; }
}
