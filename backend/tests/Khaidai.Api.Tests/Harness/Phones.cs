namespace Khaidai.Api.Tests.Harness;

public static class Phones
{
    /// <summary>
    /// A Bangladeshi mobile number nobody in this test run has yet, in the stored form 01XXXXXXXXX. Phone numbers
    /// are unique across all of Khaidai, and every test shares one database.
    /// </summary>
    public static string New() => $"01{Random.Shared.NextInt64(300_000_000, 1_000_000_000):D9}";
}
