namespace Khaidai.Core.Ordering;

/// <summary>
/// A signed-in Staff member acting on an Order, such as Voiding an item or sending a Round for Guests; what they did
/// is recorded against them, by name as it was then.
/// </summary>
public sealed record StaffHand(Guid StaffMemberId, string Name);
