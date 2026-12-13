using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Ordering;

/// <summary>
/// A phone seated at a Table: it entered the Table Code of the Table's current visit, and Staff haven't removed it.
/// Only <see cref="TableJoining.Seat(string, string)"/> makes one, so a guest-facing service that takes it can't be
/// reached by a phone that isn't seated.
/// </summary>
public sealed class SeatedPhone
{
    internal SeatedPhone(Table table, JoinedPhone phone) => (Table, Phone) = (table, phone);

    /// <summary>The Table, as it was when the phone was found seated there.</summary>
    public Table Table { get; }

    /// <summary>The phone as joined to <see cref="Table"/>'s current visit; tracked, so a service may change it.</summary>
    public JoinedPhone Phone { get; }

    public string DeviceToken => Phone.DeviceToken;

    /// <summary>The Table's visit, whose phones are told live when something in it changes.</summary>
    public TableVisit Visit => new(Table.VisitId);
}
