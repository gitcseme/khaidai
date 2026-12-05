namespace Khaidai.Core;

/// <summary>The base of every model stored as a database table: holds what they all share.</summary>
public abstract class Entity
{
    public Guid Id { get; set; }
}
