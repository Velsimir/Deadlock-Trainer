using System.Security.Cryptography;
using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public sealed record ReleaseAsset(string Name, string Url, long Size, string? Sha256);

public sealed record ReleaseInfo(string Tag, string PageUrl, List<ReleaseAsset> Assets)
{
    public ReleaseAsset? Zip(string prefix)
    {
        return Assets.FirstOrDefault(a => a.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
    }
}

public static class GitHubReleases
{
    const int QuerySeconds = 10;
    const int DownloadMinutes = 10;
    const string DigestPrefix = "sha256:";

    static readonly HttpClient Http = Create();

    public static async Task<ReleaseInfo?> LatestAsync(string api, string repo, CancellationToken cancel)
    {
        if (repo.Length == 0) return null;

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(QuerySeconds));
        using var response = await Http.GetAsync($"{api.TrimEnd('/')}/repos/{repo}/releases/latest", limit.Token);
        if (!response.IsSuccessStatusCode) return null;

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(limit.Token));
        var root = document.RootElement;
        var assets = new List<ReleaseAsset>();
        if (root.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                var digest = item.TryGetProperty("digest", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                var hash = digest != null && digest.StartsWith(DigestPrefix, StringComparison.OrdinalIgnoreCase) ? digest[DigestPrefix.Length..] : null;
                assets.Add(new ReleaseAsset(item.GetProperty("name").GetString() ?? "", item.GetProperty("browser_download_url").GetString() ?? "", item.TryGetProperty("size", out var size) ? size.GetInt64() : 0, hash));
            }
        }

        var tag = root.GetProperty("tag_name").GetString() ?? "";
        var page = root.TryGetProperty("html_url", out var url) ? url.GetString() ?? "" : "";
        return tag.Length == 0 ? null : new ReleaseInfo(tag, page, assets);
    }

    public static async Task DownloadAsync(ReleaseAsset asset, string path, CancellationToken cancel)
    {
        using (var response = await Http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, cancel))
        {
            response.EnsureSuccessStatusCode();
            await using var file = File.Create(path);
            await response.Content.CopyToAsync(file, cancel);
        }

        if (asset.Sha256 == null) return;

        await using var written = File.OpenRead(path);
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(written, cancel));
        if (!actual.Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(L.T($"Файл {asset.Name} скачан с ошибкой: контрольная сумма не совпала.", $"File {asset.Name} is corrupted: the checksum does not match."));
    }

    public static Version? ParseTag(string tag)
    {
        return Version.TryParse(tag.TrimStart('v', 'V'), out var version) ? Normalize(version) : null;
    }

    public static Version Normalize(Version version)
    {
        return new Version(version.Major, version.Minor, Math.Max(version.Build, 0));
    }

    static HttpClient Create()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(DownloadMinutes) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DeadlockTrainerLauncher");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
