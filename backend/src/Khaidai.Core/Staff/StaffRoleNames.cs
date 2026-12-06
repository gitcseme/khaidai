namespace Khaidai.Core.Staff;

/// <summary>How Roles are spelled outside Core: in Role claims, on the Team screen and in requests.</summary>
public static class StaffRoleNames
{
    /// <summary>Every Role there is.</summary>
    public static readonly StaffRoles All = Enum.GetValues<StaffRoles>().Aggregate(StaffRoles.None, (all, r) => all | r);

    /// <summary>What a request naming a Role that isn't one is told.</summary>
    public static readonly string Unknown = $"Roles are {string.Join(", ", Of(All))}.";

    /// <summary>The names of the Roles held, in the Role table's order.</summary>
    public static IReadOnlyList<string> Of(StaffRoles roles) =>
        Enum.GetValues<StaffRoles>()
            .Where(r => r != StaffRoles.None && roles.HasFlag(r))
            .Select(r => r.ToString())
            .ToList();

    /// <summary>The Roles named, spelled as <see cref="Of"/> spells them; null if any name isn't one.</summary>
    public static StaffRoles? Parse(IEnumerable<string> names)
    {
        var roles = StaffRoles.None;

        foreach (var name in names)
        {
            var role = Enum.GetValues<StaffRoles>()
                .FirstOrDefault(r => r != StaffRoles.None && r.ToString() == name);
            if (role == StaffRoles.None)
            {
                return null;
            }

            roles |= role;
        }

        return roles;
    }
}
