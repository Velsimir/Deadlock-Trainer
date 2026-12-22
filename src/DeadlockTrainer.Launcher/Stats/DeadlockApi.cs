using System.Net;
using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public sealed class RateLimitException : Exception
{
    public RateLimitException() : base(L.T("deadlock-api.com ограничил число запросов, попробуй позже.", "deadlock-api.com is limiting requests, try again later."))
    {
    }
}

public sealed class DeadlockApi
{
    static readonly HttpClient Http = Create();

    readonly string _base;

    public DeadlockApi(string apiBase)
    {
        _base = apiBase.TrimEnd('/');
    }

    public Task<JsonDocument?> HistoryAsync(long accountId, CancellationToken cancel)
    {
        return GetAsync($"/v1/players/{accountId}/match-history", cancel);
    }

    public Task<JsonDocument?> MatchAsync(long matchId, CancellationToken cancel)
    {
        return GetAsync($"/v1/matches/{matchId}/metadata", cancel);
    }

    public Task<JsonDocument?> HeroesAsync(string language, CancellationToken cancel)
    {
        return GetAsync("/v1/assets/heroes?language=" + Uri.EscapeDataString(language), cancel);
    }

    public Task<JsonDocument?> ItemsAsync(string language, CancellationToken cancel)
    {
        return GetAsync("/v1/assets/items?language=" + Uri.EscapeDataString(language), cancel);
    }

    public Task<JsonDocument?> ItemStatsAsync(int heroId, int enemyHeroId, int minBadge, CancellationToken cancel)
    {
        return GetAsync($"/v1/analytics/item-stats?hero_id={heroId}" + (enemyHeroId > 0 ? "&enemy_hero_ids=" + enemyHeroId : "") + Badge(minBadge), cancel);
    }

    public Task<JsonDocument?> HeroStatsAsync(int minBadge, CancellationToken cancel)
    {
        return GetAsync("/v1/analytics/hero-stats?bucket=no_bucket" + Badge(minBadge), cancel);
    }

    public Task<JsonDocument?> HeroCounterStatsAsync(int minBadge, CancellationToken cancel)
    {
        return GetAsync("/v1/analytics/hero-counter-stats?same_lane_filter=false" + Badge(minBadge), cancel);
    }

    static string Badge(int minBadge)
    {
        return minBadge > 0 ? "&min_average_badge=" + minBadge : "";
    }

    public Task<byte[]> BytesAsync(string url, CancellationToken cancel)
    {
        return Http.GetByteArrayAsync(url, cancel);
    }

    async Task<JsonDocument?> GetAsync(string path, CancellationToken cancel)
    {
        using var response = await Http.GetAsync(_base + path, HttpCompletionOption.ResponseHeadersRead, cancel);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new RateLimitException();
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancel);
        return await JsonDocument.ParseAsync(stream, default, cancel);
    }

    static HttpClient Create()
    {
        var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DeadlockTrainerLauncher");
        return client;
    }
}

public static class Json
{
    public static int Int(JsonElement element, string name)
    {
        return (int)Long(element, name);
    }

    public static long Long(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value)) return 0;
        return Number(value);
    }

    public static long Number(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt64(out var whole) ? whole : (long)value.GetDouble(),
            JsonValueKind.String => long.TryParse(value.GetString(), out var parsed) ? parsed : 0,
            JsonValueKind.True => 1,
            _ => 0,
        };
    }

    public static string Text(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value)) return "";
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? "" : value.GetRawText();
    }

    public static IEnumerable<JsonElement> Items(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array) return [];
        return value.EnumerateArray();
    }
}
