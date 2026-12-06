using System.Text.Json;

namespace FaviconCleaner;

internal sealed record BrowserProfile(string Browser, string Name, string Folder, BrowserKind? Kind = null)
{
    internal string DatabasePath => Path.Combine(Folder, "Favicons");
}

internal static class BrowserProfiles
{
    private static readonly (BrowserKind Kind, string Name, string RelativePath)[] Browsers =
    [
        (BrowserKind.Chrome, "Google Chrome", @"Google\Chrome\User Data"),
        (BrowserKind.Edge, "Microsoft Edge", @"Microsoft\Edge\User Data"),
        (BrowserKind.Brave, "Brave", @"BraveSoftware\Brave-Browser\User Data"),
        (BrowserKind.Vivaldi, "Vivaldi", @"Vivaldi\User Data"),
        (BrowserKind.Chromium, "Chromium", @"Chromium\User Data")
    ];

    internal static IEnumerable<BrowserProfile> Discover()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(localAppData))
        {
            yield break;
        }

        foreach (var (kind, browser, relativePath) in Browsers)
        {
            string root = Path.Combine(localAppData, relativePath);
            string[] folders = GetProfileFolders(root);
            if (folders.Length == 0)
            {
                continue;
            }

            var names = ReadProfileNames(root);
            foreach (string folder in folders)
            {
                string id = Path.GetFileName(folder);
                string name = names.TryGetValue(id, out string? displayName) ? $"{displayName} ({id})" : id;
                yield return new BrowserProfile(browser, name, folder, kind);
            }
        }
    }

    internal static BrowserProfile CreateManualProfile(string folder)
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string name = Path.GetFileName(folder);
        if (!string.IsNullOrEmpty(localAppData))
        {
            foreach (var (kind, browser, relativePath) in Browsers)
            {
                string root = Path.Combine(localAppData, relativePath);
                if (folder.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    return new BrowserProfile(browser, name, folder, kind);
                }
            }
        }

        return new BrowserProfile("手动添加", name, folder);
    }

    private static string[] GetProfileFolders(string root)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        try
        {
            return Directory.EnumerateDirectories(root)
                .Where(folder => Path.GetFileName(folder) is not ("System Profile" or "Guest Profile") &&
                    File.Exists(Path.Combine(folder, "Favicons")))
                .OrderBy(folder => folder, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static Dictionary<string, string> ReadProfileNames(string root)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var stream = new FileStream(Path.Combine(root, "Local State"), FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("profile", out var profile) || profile.ValueKind != JsonValueKind.Object ||
                !profile.TryGetProperty("info_cache", out var cache) || cache.ValueKind != JsonValueKind.Object)
            {
                return names;
            }

            foreach (var entry in cache.EnumerateObject())
            {
                if (entry.Value.ValueKind == JsonValueKind.Object && entry.Value.TryGetProperty("name", out var name) &&
                    name.ValueKind == JsonValueKind.String && name.GetString() is { Length: > 0 } displayName)
                {
                    names[entry.Name] = displayName;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // The profile folder is enough if the display name is unavailable.
        }

        return names;
    }
}
