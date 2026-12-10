using System.Text.Json;

namespace Khaidai.Api.Tests.Harness;

/// <summary>What a refused request tells the apps, in its ProblemDetails body.</summary>
public static class Problems
{
    /// <summary>The "detail" the apps show the person: why the request was refused.</summary>
    public static async Task<string?> ProblemDetail(this HttpResponseMessage response) =>
        (await Body(response)).TryGetProperty("detail", out var detail) ? detail.GetString() : null;

    /// <summary>Until when a locked-out account stays locked, if the refusal says.</summary>
    public static async Task<DateTimeOffset?> LockedUntil(this HttpResponseMessage response) =>
        (await Body(response)).TryGetProperty("lockedUntil", out var until) ? until.GetDateTimeOffset() : null;

    /// <summary>After a wrong code, how many more tries are allowed before a lockout, if the refusal says.</summary>
    public static async Task<int?> TriesLeft(this HttpResponseMessage response) =>
        (await Body(response)).TryGetProperty("triesLeft", out var left) ? left.GetInt32() : null;

    /// <summary>Which of Khaidai's fixed limits a refusal hit, such as "RoundsPerPhone", if it says.</summary>
    public static async Task<string?> Limit(this HttpResponseMessage response) =>
        (await Body(response)).TryGetProperty("limit", out var limit) ? limit.GetString() : null;

    /// <summary>After a refusal for going too fast, how many seconds to wait before trying again, if it says.</summary>
    public static async Task<int?> RetryAfterSeconds(this HttpResponseMessage response) =>
        (await Body(response)).TryGetProperty("retryAfterSeconds", out var seconds) ? seconds.GetInt32() : null;

    /// <summary>The body as JSON; read as a string, so a test can ask about it more than once.</summary>
    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
}
