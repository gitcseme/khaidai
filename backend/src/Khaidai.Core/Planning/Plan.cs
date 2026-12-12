using System.Buffers.Text;
using System.Security.Cryptography;
using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Planning;

/// <summary>
/// The Menu Items a group picks together for one Restaurant before they arrive, shared by its link. Anyone with the
/// link joins and picks; the Restaurant sees nothing of it. It is deleted <see cref="Lifetime"/> after its last change.
/// </summary>
public sealed class Plan : Entity, IRestaurantOwned
{
    /// <summary>How long a Plan lasts after its last change.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    /// <summary>The longest name a Plan may have.</summary>
    public const int MaxNameLength = 60;

    /// <summary>How many characters a Plan Code has.</summary>
    public const int CodeLength = 6;

    /// <summary>The characters of a Plan Code: no 0 or O, no 1 or I, which people mix up.</summary>
    public const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>How many characters a Plan's key has: 16 random bytes in unpadded base64url.</summary>
    public const int KeyLength = 22;

    public Guid RestaurantId { get; set; }

    /// <summary>The Plan's unguessable id, 128 random bits, in its URL: only those given the link find it.</summary>
    public required string Key { get; set; }

    /// <summary>The short code that brings the Plan back at its Restaurant, unique there.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    /// <summary>When someone last joined or changed their picks; the Plan lasts <see cref="Lifetime"/> from then.</summary>
    public DateTimeOffset ChangedAt { get; set; }

    /// <summary>When the Plan is deleted, unless it changes before.</summary>
    public DateTimeOffset AvailableUntil => ChangedAt + Lifetime;

    public static string NewKey() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));

    public static string NewCode() => RandomNumberGenerator.GetString(CodeAlphabet, CodeLength);
}

/// <summary>Someone picking in a Plan: a phone (its device token) under the display name its Guest picked.</summary>
public sealed class PlanPerson : Entity, IRestaurantOwned
{
    /// <summary>The longest display name a Guest may pick, as at the Table.</summary>
    public const int MaxNameLength = 30;

    public Guid RestaurantId { get; set; }

    public Guid PlanId { get; set; }

    public required string DeviceToken { get; set; }

    public required string Name { get; set; }

    public DateTimeOffset JoinedAt { get; set; }

    /// <summary>Their picks, in the order they made them; only their own phone changes them.</summary>
    public List<PlanPick> Picks { get; set; } = [];
}

/// <summary>A pick in a Plan: a Menu Item with the Options picked for it, and how many.</summary>
public sealed record PlanPick
{
    public Guid MenuItemId { get; set; }

    public int Quantity { get; set; }

    public List<Guid> OptionIds { get; set; } = [];
}
