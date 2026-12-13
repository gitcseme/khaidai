using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Khaidai.Api.Tests.Harness;

/// <summary>
/// A screen watching the live hub: it hears "something changed" hints, as the apps do, and reloads over HTTP. Each
/// screen says only which hints it watches (one of the hub's Watch methods) and how it reloads.
/// </summary>
public abstract class LiveScreen : IAsyncDisposable
{
    private readonly Channel<string> _hints = Channel.CreateUnbounded<string>();
    private HubConnection? _hub;

    /// <summary>
    /// Connects <paramref name="screen"/> as a Staff device, signed in or not: the hub decides by its session.
    /// </summary>
    protected static Task<TScreen> Watch<TScreen>(
        TScreen screen,
        KhaidaiApp app,
        StaffDevice device,
        string watch,
        params object?[] args)
        where TScreen : LiveScreen =>
        Watch(screen, Hub(app, device.Handler, deviceToken: null), watch, args);

    /// <summary>
    /// Connects <paramref name="screen"/> as a Guest phone, whose device token travels in the header the Guest app
    /// mirrors it in.
    /// </summary>
    protected static async Task<TScreen> Watch<TScreen>(
        TScreen screen,
        KhaidaiApp app,
        GuestPhone phone,
        string watch,
        params object?[] args)
        where TScreen : LiveScreen =>
        await Watch(screen, Hub(app, app.Server.CreateHandler, await phone.DeviceToken()), watch, args);

    /// <summary>Waits for the next "something changed" hint pushed to this screen.</summary>
    public async Task<string> NextHint()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        return await _hints.Reader.ReadAsync(timeout.Token);
    }

    public async Task<bool> HeardAHintWithin(TimeSpan wait)
    {
        using var timeout = new CancellationTokenSource(wait);

        try
        {
            await _hints.Reader.ReadAsync(timeout.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_hub is not null)
        {
            await _hub.DisposeAsync();
        }
    }

    private static HubConnection Hub(KhaidaiApp app, Func<HttpMessageHandler> handler, string? deviceToken) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(app.Server.BaseAddress, "/hubs/live"), o =>
            {
                o.HttpMessageHandlerFactory = _ => handler();
                o.Transports = HttpTransportType.LongPolling;
                if (deviceToken is not null)
                {
                    o.Headers["X-Device-Token"] = deviceToken;
                }
            })
            .Build();

    private static async Task<TScreen> Watch<TScreen>(TScreen screen, HubConnection hub, string watch, object?[] args)
        where TScreen : LiveScreen
    {
        screen._hub = hub;
        hub.On<Hint>("changed", h => screen._hints.Writer.TryWrite(h.Topic));

        try
        {
            await hub.StartAsync();
            await hub.InvokeCoreAsync(watch, args);
        }
        catch
        {
            await hub.DisposeAsync();
            throw;
        }

        return screen;
    }

    private sealed record Hint(string Topic);
}
