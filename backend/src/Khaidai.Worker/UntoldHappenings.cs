using Khaidai.Core;

namespace Khaidai.Worker;

/// <summary>
/// The worker has no live hub, so no screen hears it directly: its jobs tell Manager screens through
/// <see cref="Khaidai.Core.Ordering.ManagerAlerts.Channel"/>, which the API relays.
/// </summary>
public sealed class UntoldHappenings : IHappenings
{
    public Task Tell(Happening happening) => Task.CompletedTask;
}
