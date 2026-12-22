using System.Security.Cryptography;
using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public sealed record ClientManifest(int Version, string Sha256, string Url);

public static class ClientAddon
{
    const int QuerySeconds = 15;
    const int DownloadSeconds = 120;
    const int MaxBytes = 64 * 1024 * 1024;
    const string TempName = "deadlocktrainer.client.part";

    static readonly HttpClient Http = Create();

    public static async Task<ClientManifest?> LatestAsync(string api, CancellationToken cancel)
    {
        var root = api.TrimEnd('/');
        using var limit = Limit(cancel, QuerySeconds);
        using var response = await Http.GetAsync(root + "/api/bootstrap", limit.Token);
        if (!response.IsSuccessStatusCode) return null;

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(limit.Token));
        var json = document.RootElement;
        var manifest = new ClientManifest(Json.Int(json, "version"), Json.Text(json, "sha256"), Json.Text(json, "download_url"));
        if (manifest.Version <= 0 || manifest.Sha256.Length != 64) return null;
        if (!Uri.TryCreate(manifest.Url, UriKind.Absolute, out var url) || url.Host != new Uri(root).Host || url.Scheme != Uri.UriSchemeHttps && !url.IsLoopback)
            throw new InvalidOperationException(L.T("Клиент Deadworks предлагают скачать с чужого адреса — установка отменена.", "The Deadworks client points to a foreign address — installation cancelled."));
        return manifest;
    }

    public static async Task<byte[]> DownloadAsync(ClientManifest manifest, CancellationToken cancel)
    {
        using var limit = Limit(cancel, DownloadSeconds);
        var packed = await Http.GetByteArrayAsync(manifest.Url, limit.Token);
        var content = await Task.Run(() => manifest.Url.EndsWith(".bz2", StringComparison.OrdinalIgnoreCase) ? BZip2.Decompress(packed, MaxBytes) : packed, limit.Token);
        if (!Convert.ToHexString(SHA256.HashData(content)).Equals(manifest.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(L.T("Клиент Deadworks скачан с ошибкой: контрольная сумма не совпала.", "The Deadworks client is corrupted: the checksum does not match."));
        return content;
    }

    public static void Write(string target, byte[] content)
    {
        var folder = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(folder);
        var temp = Path.Combine(folder, TempName);
        try
        {
            File.WriteAllBytes(temp, content);
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static string HashOf(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(file));
    }

    static CancellationTokenSource Limit(CancellationToken cancel, int seconds)
    {
        var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(seconds));
        return limit;
    }

    static HttpClient Create()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxBytes };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DeadlockTrainerLauncher");
        return client;
    }
}
