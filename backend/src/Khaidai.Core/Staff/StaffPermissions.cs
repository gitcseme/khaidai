namespace Khaidai.Core.Staff;

/// <summary>The rows of the spec's Role table: what a Staff action needs.</summary>
public enum StaffPermission
{
    /// <summary>See Rounds, Accept, ETA, Ready, Void a whole Round before Accept, mark Sold Out.</summary>
    Kitchen,

    VoidItems,

    /// <summary>See Table Codes; send Table Messages.</summary>
    TableCodesAndMessages,

    /// <summary>Receive Waiter Calls and Bill requests; tap "Going".</summary>
    WaiterCalls,

    SubmitRoundsForGuests,

    /// <summary>Record Payments; move an Order to a free Table; remove a phone.</summary>
    PaymentsAndPhones,

    /// <summary>Discount, Clear Table, reopen a paid Bill, new Table Code, Menu, Tables, settings, Go live.</summary>
    RunTheRestaurant,

    /// <summary>Manage Kitchen, Waiter and Cashier Staff.</summary>
    ManageStaff,

    ManageManagersAndOwners,

    /// <summary>Managers see today's Orders; Owners any date. The date rule lives with the Orders list.</summary>
    OrdersList,

    /// <summary>Change a Round's Accept, ETA or Ready once the Kitchen's 10-second undo has run out.</summary>
    ChangeRoundsLater,
}

/// <summary>The spec's Role table, in one place. A Staff member may act if any of their Roles allows it.</summary>
public static class StaffPermissions
{
    private const StaffRoles Managers = StaffRoles.Manager | StaffRoles.Owner;

    public static StaffRoles AllowedRoles(StaffPermission permission) => permission switch
    {
        StaffPermission.Kitchen => StaffRoles.Kitchen | Managers,
        StaffPermission.VoidItems => StaffRoles.Kitchen | StaffRoles.Cashier | Managers,
        StaffPermission.TableCodesAndMessages =>
            StaffRoles.Kitchen | StaffRoles.Waiter | StaffRoles.Cashier | Managers,
        StaffPermission.WaiterCalls => StaffRoles.Waiter | StaffRoles.Cashier | Managers,
        StaffPermission.SubmitRoundsForGuests => StaffRoles.Waiter | StaffRoles.Cashier | Managers,
        StaffPermission.PaymentsAndPhones => StaffRoles.Cashier | Managers,
        StaffPermission.RunTheRestaurant => Managers,
        StaffPermission.ManageStaff => Managers,
        StaffPermission.ManageManagersAndOwners => StaffRoles.Owner,
        StaffPermission.OrdersList => Managers,
        StaffPermission.ChangeRoundsLater => Managers,
        _ => throw new ArgumentOutOfRangeException(nameof(permission), permission, null),
    };

    /// <summary>What a Staff member holding <paramref name="roles"/> may do, in the Role table's order.</summary>
    public static IReadOnlyList<StaffPermission> Of(StaffRoles roles) =>
        Enum.GetValues<StaffPermission>().Where(p => (roles & AllowedRoles(p)) != 0).ToList();
}
