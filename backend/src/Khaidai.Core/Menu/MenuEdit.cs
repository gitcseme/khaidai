using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Menu;

public enum EditorKind
{
    Staff,
    KhaidaiAdmin,
}

/// <summary>Who is editing a Menu: one of the Restaurant's Staff, or Khaidai Admin on its behalf.</summary>
public sealed record Editor(EditorKind Kind, Guid Id, string Name);

/// <summary>One change to a Restaurant's Menu, recorded against who made it.</summary>
public sealed class MenuEdit : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public DateTimeOffset At { get; set; }

    public EditorKind EditorKind { get; set; }

    /// <summary>The Staff member's or the Khaidai Admin's id.</summary>
    public Guid EditorId { get; set; }

    /// <summary>Their name (a Khaidai Admin's email) when they made the change.</summary>
    public required string EditorName { get; set; }

    /// <summary>What changed, in a sentence for the Menu editor's history: "Added Kacchi Biryani".</summary>
    public required string What { get; set; }

    /// <summary>The record of a change <paramref name="editor"/> made to a Restaurant's Menu just now.</summary>
    public static MenuEdit By(Editor editor, Guid restaurantId, DateTimeOffset at, string what) => new()
    {
        Id = Guid.CreateVersion7(),
        RestaurantId = restaurantId,
        At = at,
        EditorKind = editor.Kind,
        EditorId = editor.Id,
        EditorName = editor.Name,
        What = what,
    };
}
