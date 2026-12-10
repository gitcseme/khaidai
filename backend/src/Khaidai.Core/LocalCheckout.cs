using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Khaidai.Core;

/// <summary>
/// Lets a second checkout of the repo (a git worktree) run beside the first, on its own ports and database. The
/// optional, gitignored <c>.env.local</c> at the repo root holds <c>KEY=value</c> lines; the web apps and the
/// Playwright config read the same file. Call it in Development only.
/// </summary>
public static class LocalCheckout
{
    public const string FileName = ".env.local";

    /// <summary>
    /// Reads <c>.env.local</c> from the repo that holds <paramref name="contentRootPath"/>, if there is one, and
    /// returns the settings it changes: <c>urls</c> (<c>KHAIDAI_API_PORT</c>), <c>GuestApp:BaseUrl</c>
    /// (<c>KHAIDAI_GUEST_PORT</c>) and the connection string's database (<c>KHAIDAI_DATABASE</c>).
    /// </summary>
    public static IReadOnlyDictionary<string, string?> Settings(IConfiguration configuration, string contentRootPath)
    {
        var settings = new Dictionary<string, string?>();
        var file = Find(contentRootPath);
        if (file is null)
        {
            return settings;
        }

        var values = Parse(File.ReadAllLines(file));

        if (values.TryGetValue("KHAIDAI_API_PORT", out var apiPort))
        {
            settings["urls"] = $"http://localhost:{apiPort}";
        }

        if (values.TryGetValue("KHAIDAI_GUEST_PORT", out var guestPort))
        {
            settings["GuestApp:BaseUrl"] = $"http://localhost:{guestPort}";
        }

        var connectionString = configuration.GetConnectionString(CoreServiceCollectionExtensions.ConnectionStringName);
        if (values.TryGetValue("KHAIDAI_DATABASE", out var database) && connectionString is not null)
        {
            settings[$"ConnectionStrings:{CoreServiceCollectionExtensions.ConnectionStringName}"] =
                new NpgsqlConnectionStringBuilder(connectionString) { Database = database }.ConnectionString;
        }

        return settings;
    }

    // Walks up to the repo root: the folder with .git, a directory in the main checkout and a file in a worktree.
    private static string? Find(string from)
    {
        for (var dir = new DirectoryInfo(from); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, FileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            if (Path.Exists(Path.Combine(dir.FullName, ".git")))
            {
                return null;
            }
        }

        return null;
    }

    private static Dictionary<string, string> Parse(IEnumerable<string> lines) =>
        lines
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#') && line.Contains('='))
            .Select(line => line.Split('=', 2))
            .ToDictionary(pair => pair[0].Trim(), pair => pair[1].Trim().Trim('"'));
}
