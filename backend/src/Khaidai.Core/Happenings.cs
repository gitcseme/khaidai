namespace Khaidai.Core;

/// <summary>
/// Something that happened which the screens showing it hear of, such as a Round sent or a Payment taken. Each module
/// says what happened in its own words, next to the rule that made it happen; plumbing only.
/// </summary>
public abstract record Happening;

/// <summary>
/// Where a Core service tells what happened, once its unit of work has committed, and never for something refused
/// or failed: live updates "push a hint, reload the state", so the API tells the screens showing it to reload.
/// Which screens hear of which happening is the API's one mapping (<c>LiveHints</c>), not the service's.
/// </summary>
public interface IHappenings
{
    Task Tell(Happening happening);
}
