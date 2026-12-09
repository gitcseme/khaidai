using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- The Kitchen's work on a Round: Accept with an ETA, change it, Ready, undo, Void ----

public sealed record EtaRequest(int EtaMinutes);

/// <param name="Reason">From the fixed list: "SoldOut", "GuestChangedMind", "WrongItem", "MistakenOrPrank", "Other".</param>
public sealed record VoidRequest(string Reason);

/// <summary>What the Kitchen screen may undo of a Round: its last step, for so many seconds more (null: no limit).</summary>
public sealed record KitchenUndoDto(string Step, int? SecondsLeft);

/// <summary>The Kitchen screen working a Round through its statuses.</summary>
public static class KitchenWork
{
    public static Task<HttpResponseMessage> Accept(this StaffDevice device, Guid roundId, int etaMinutes) =>
        device.Http.PostAsJsonAsync($"{StaffDevice.KitchenRoundsPath}/{roundId}/accept", new EtaRequest(etaMinutes));

    public static Task<HttpResponseMessage> ChangeEta(this StaffDevice device, Guid roundId, int etaMinutes) =>
        device.Http.PostAsJsonAsync($"{StaffDevice.KitchenRoundsPath}/{roundId}/eta", new EtaRequest(etaMinutes));

    public static Task<HttpResponseMessage> MarkReady(this StaffDevice device, Guid roundId) =>
        device.Http.PostAsync($"{StaffDevice.KitchenRoundsPath}/{roundId}/ready", null);

    public static Task<HttpResponseMessage> Undo(this StaffDevice device, Guid roundId) =>
        device.Http.PostAsync($"{StaffDevice.KitchenRoundsPath}/{roundId}/undo", null);

    public static Task<HttpResponseMessage> VoidRound(this StaffDevice device, Guid roundId, string reason) =>
        device.Http.PostAsJsonAsync($"{StaffDevice.KitchenRoundsPath}/{roundId}/void", new VoidRequest(reason));

    public static async Task<IReadOnlyList<KitchenRoundDto>> KitchenRounds(this StaffDevice device) =>
        (await device.Http.GetFromJsonAsync<List<KitchenRoundDto>>(StaffDevice.KitchenRoundsPath))!;
}
