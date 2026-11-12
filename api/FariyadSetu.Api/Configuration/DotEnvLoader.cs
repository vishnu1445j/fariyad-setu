namespace FariyadSetu.Api.Configuration;

/// <summary>
/// Reads infra/.env and folds it into IConfiguration.
///
/// CLAUDE.md section 9 makes infra/.env the single place secrets live - not appsettings.json,
/// which is committed. Keys land in configuration under their own name (DB_HOST) and the
/// database ones are also combined into ConnectionStrings:Default.
/// </summary>
public static class DotEnvLoader
{
    /// <summary>Walks up from the content root looking for infra/.env, and loads it if found.</summary>
    public static void AddRepoDotEnv(this IConfigurationBuilder builder, string contentRootPath)
    {
        var repoRoot = FindRepoRoot(contentRootPath);
        if (repoRoot is null) return;

        var envPath = Path.Combine(repoRoot, "infra", ".env");
        if (!File.Exists(envPath)) return;

        var values = Parse(File.ReadAllLines(envPath));
        values["RepoRoot"] = repoRoot;
        values["DataDir"] = Path.Combine(repoRoot, "data");

        if (BuildConnectionString(values) is { } cs)
        {
            values["ConnectionStrings:Default"] = cs;
        }

        builder.AddInMemoryCollection(values!);
    }

    /// <summary>The repo root is the folder that holds both infra/ and data/.</summary>
    public static string? FindRepoRoot(string startPath)
    {
        var dir = new DirectoryInfo(startPath);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "infra")) &&
                Directory.Exists(Path.Combine(dir.FullName, "data")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return null;
    }

    public static Dictionary<string, string?> Parse(IEnumerable<string> lines)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            var i = line.IndexOf('=');
            if (i < 1) continue;

            var key = line[..i].Trim();
            var value = line[(i + 1)..].Trim();

            // Strip one layer of quotes, or a trailing inline comment on an unquoted value.
            if (value.Length >= 2 &&
                ((value.StartsWith('"') && value.EndsWith('"')) ||
                 (value.StartsWith('\'') && value.EndsWith('\''))))
            {
                value = value[1..^1];
            }
            else
            {
                var hash = value.IndexOf(" #", StringComparison.Ordinal);
                if (hash >= 0) value = value[..hash].Trim();
            }

            values[key] = value;
        }
        return values;
    }

    private static string? BuildConnectionString(IDictionary<string, string?> v)
    {
        string? Get(string k) => v.TryGetValue(k, out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;

        var host = Get("DB_HOST") ?? "localhost";
        var port = Get("DB_PORT") ?? "5432";
        var db = Get("DB_NAME");
        var user = Get("DB_USER");
        var pass = Get("DB_PASSWORD");

        if (db is null || user is null || pass is null) return null;

        return $"Host={host};Port={port};Database={db};Username={user};Password={pass}";
    }
}
