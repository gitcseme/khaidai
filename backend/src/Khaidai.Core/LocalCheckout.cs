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

    /// <summary>The folder at the repo root that keeps a checkout's uploaded media; gitignored.</summary>
    public const string MediaFolder = ".media";

    /// <summary>
    /// The settings for the checkout that holds <paramref name="contentRootPath"/>: the local media store's folder
    /// (<c>Media:LocalRoot</c>) at the repo root, unless configured, so the API and the worker share it. Then, from
    /// <c>.env.local</c> if there is one, <c>urls</c> (<c>KHAIDAI_API_PORT</c>), <c>GuestApp:BaseUrl</c>
    /// (<c>KHAIDAI_GUEST_PORT</c>) and the connection string's database (<c>KHAIDAI_DATABASE</c>).
    /// </summary>
    public static IReadOnlyDictionary<string, string?> Settings(IConfiguration configuration, string contentRootPath)
    {
        var settings = new Dictionary<string, string?>();
        var root = RepoRoot(contentRootPath);
        if (root is null)
        {
            return settings;
        }

        if (configuration["Media:LocalRoot"] is null)
        {
            settings["Media:LocalRoot"] = Path.Combine(root, MediaFolder);
        }

        var file = Path.Combine(root, FileName);
        if (!File.Exists(file))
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
    private static string? RepoRoot(string from)
    {
        for (var dir = new DirectoryInfo(from); dir is not null; dir = dir.Parent)
        {
            if (Path.Exists(Path.Combine(dir.FullName, ".git")))
            {
                return dir.FullName;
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
