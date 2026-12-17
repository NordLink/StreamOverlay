
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

public class TwitchBadgeService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly TwitchAuthService _authService;
    private readonly TwitchOptions _options;
    private readonly ILogger<TwitchBadgeService> _logger;
    private readonly IMemoryCache _cache;

    private const string GlobalBadgesCacheKey = "badges_global";

    private static readonly TimeSpan BadgeCacheDuration =
        TimeSpan.FromHours(6);

    private static readonly TimeSpan BroadcasterIdCacheDuration =
        TimeSpan.FromHours(24);

    public TwitchBadgeService(
        IHttpClientFactory httpClientFactory,
        TwitchAuthService authService,
        IOptions<TwitchOptions> options,
        ILogger<TwitchBadgeService> logger,
        IMemoryCache cache)
    {
        _httpClientFactory = httpClientFactory;
        _authService = authService;
        _options = options.Value;
        _logger = logger;
        _cache = cache;
    }

    // ============================================================
    // Получение URL значка
    // ============================================================

    public async Task<string?> GetBadgeUrlAsync(
        string setId,
        string? version,
        string? broadcasterLogin,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(setId) ||
            string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        // 1. Сначала проверяем кастомные значки канала.
        if (!string.IsNullOrWhiteSpace(broadcasterLogin))
        {
            var broadcasterSets = await LoadBroadcasterBadgesAsync(
                broadcasterLogin,
                ct
            );

            if (broadcasterSets != null)
            {
                var set = broadcasterSets.FirstOrDefault(
                    s => s.SetId == setId
                );

                if (set != null)
                {
                    var badgeVersion = set.Versions.FirstOrDefault(
                        v => v.Id == version
                    );

                    var url = GetImageUrl(badgeVersion);

                    if (!string.IsNullOrWhiteSpace(url))
                        return url;
                }
            }
        }

        // 2. Если кастомный значок не найден,
        // проверяем глобальные значки Twitch.
        var globalSets = await LoadGlobalBadgesAsync(ct);

        if (globalSets == null)
            return null;

        var globalSet = globalSets.FirstOrDefault(
            s => s.SetId == setId
        );

        if (globalSet == null)
            return null;

        var globalVersion = globalSet.Versions.FirstOrDefault(
            v => v.Id == version
        );

        return GetImageUrl(globalVersion);
    }

    // ============================================================
    // Получение URL изображения значка
    // ============================================================

    private static string? GetImageUrl(BadgeVersion? version)
    {
        return version?.ImageUrl1x
            ?? version?.ImageUrl2x
            ?? version?.ImageUrl4x;
    }

    // ============================================================
    // Загрузка глобальных значков
    // ============================================================

    private async Task<BadgeSet[]?> LoadGlobalBadgesAsync(
        CancellationToken ct)
    {
        if (_cache.TryGetValue<BadgeSet[]>(
            GlobalBadgesCacheKey, out var cached))
        {
            return cached;
        }

        try
        {
            var token = await _authService.GetClientCredentialsAsync(ct);

            if (token == null)
            {
                _logger.LogWarning(
                    "No app token available for global badges API"
                );

                return null;
            }

            var http = _httpClientFactory.CreateClient();

            using var req = new HttpRequestMessage(
                HttpMethod.Get,
                "https://api.twitch.tv/helix/chat/badges/global"
            );

            AddHeaders(req, token.AccessToken);

            using var resp = await http.SendAsync(req, ct);

            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Не удалось загрузить глобальные значки Twitch: {Status}",
                    resp.StatusCode
                );

                return null;
            }

            using var doc = JsonDocument.Parse(
                await resp.Content.ReadAsStringAsync(ct)
            );

            var sets = ParseBadgeSets(doc);

            _cache.Set(
                GlobalBadgesCacheKey,
                sets,
                BadgeCacheDuration
            );

            _logger.LogInformation(
                "Загружено глобальных наборов значков Twitch: {Count}",
                sets.Length
            );

            return sets;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Ошибка загрузки глобальных значков Twitch"
            );

            return null;
        }
    }

    // ============================================================
    // Загрузка кастомных значков канала
    // Подписчики + Bits
    // ============================================================

    public async Task<BadgeSet[]?> LoadBroadcasterBadgesAsync(
        string broadcasterLogin,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(broadcasterLogin))
            return null;

        broadcasterLogin = broadcasterLogin
            .Trim()
            .ToLowerInvariant();

        var cacheKey = $"badges_broadcaster_{broadcasterLogin}";

        // Проверяем кэш кастомных значков.
        if (_cache.TryGetValue<BadgeSet[]>(
            cacheKey, out var cached))
        {
            return cached;
        }

        try
        {
            // Получаем App Access Token.
            var token = await _authService.GetClientCredentialsAsync(ct);

            if (token == null)
            {
                _logger.LogWarning(
                    "No app token available for broadcaster badges API"
                );

                return null;
            }

            var http = _httpClientFactory.CreateClient();

            // ----------------------------------------------------
            // 1. Получаем ID стримера по его логину.
            // ----------------------------------------------------

            var broadcasterIdKey =
                $"broadcaster_id_{broadcasterLogin}";

            if (!_cache.TryGetValue<string>(
                broadcasterIdKey, out var broadcasterId))
            {
                var encodedLogin = Uri.EscapeDataString(
                    broadcasterLogin
                );

                using var userReq = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"https://api.twitch.tv/helix/users?login={encodedLogin}"
                );

                AddHeaders(userReq, token.AccessToken);

                using var userResp = await http.SendAsync(
                    userReq,
                    ct
                );

                if (!userResp.IsSuccessStatusCode)
                {
                    _logger.LogWarning(
                        "Не удалось получить ID стримера {Login}: {Status}",
                        broadcasterLogin,
                        userResp.StatusCode
                    );

                    return null;
                }

                using var userDoc = JsonDocument.Parse(
                    await userResp.Content.ReadAsStringAsync(ct)
                );

                var userData = userDoc.RootElement
                    .GetProperty("data");

                if (userData.GetArrayLength() == 0)
                {
                    _logger.LogWarning(
                        "Стример {Login} не найден в Twitch",
                        broadcasterLogin
                    );

                    return null;
                }

                broadcasterId = userData[0]
                    .GetProperty("id")
                    .GetString();

                if (string.IsNullOrWhiteSpace(broadcasterId))
                    return null;

                _cache.Set(
                    broadcasterIdKey,
                    broadcasterId,
                    BroadcasterIdCacheDuration
                );
            }

            // ----------------------------------------------------
            // 2. Загружаем кастомные значки канала.
            // ----------------------------------------------------

            using var req = new HttpRequestMessage(
                HttpMethod.Get,
                $"https://api.twitch.tv/helix/chat/badges?broadcaster_id={broadcasterId}"
            );

            AddHeaders(req, token.AccessToken);

            using var resp = await http.SendAsync(req, ct);

            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Не удалось загрузить кастомные значки канала {Login}: {Status}",
                    broadcasterLogin,
                    resp.StatusCode
                );

                return null;
            }

            using var doc = JsonDocument.Parse(
                await resp.Content.ReadAsStringAsync(ct)
            );

            var sets = ParseBadgeSets(doc);

            // Сохраняем кастомные значки на 6 часов.
            _cache.Set(
                cacheKey,
                sets,
                BadgeCacheDuration
            );

            _logger.LogInformation(
                "Загружено кастомных наборов значков канала {Login}: {Count}",
                broadcasterLogin,
                sets.Length
            );

            foreach (var set in sets)
            {
                _logger.LogDebug(
                    "Кастомный набор значков: {SetId}, версий: {Count}",
                    set.SetId,
                    set.Versions.Length
                );
            }

            return sets;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Ошибка загрузки кастомных значков канала {Login}",
                broadcasterLogin
            );

            return null;
        }
    }

    // ============================================================
    // Общий разбор JSON значков Twitch
    // ============================================================

    private static BadgeSet[] ParseBadgeSets(JsonDocument doc)
    {
        var data = doc.RootElement.GetProperty("data");

        var list = new List<BadgeSet>();

        foreach (var el in data.EnumerateArray())
        {
            var setId = el
                .GetProperty("set_id")
                .GetString() ?? string.Empty;

            var versions = new List<BadgeVersion>();

            foreach (var v in el.GetProperty("versions").EnumerateArray())
            {
                var versionId = v
                    .GetProperty("id")
                    .GetString() ?? string.Empty;

                versions.Add(new BadgeVersion(
                    versionId,
                    ReadString(v, "image_url_1x"),
                    ReadString(v, "image_url_2x"),
                    ReadString(v, "image_url_4x")
                ));
            }

            list.Add(new BadgeSet(
                setId,
                versions.ToArray()
            ));
        }

        return list.ToArray();
    }

    // ============================================================
    // Безопасное получение строк из JSON
    // ============================================================

    private static string? ReadString(
        JsonElement element,
        string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var property) &&
            property.ValueKind == JsonValueKind.String)
        {
            return property.GetString();
        }

        return null;
    }

    // ============================================================
    // Заголовки Twitch API
    // ============================================================

    private void AddHeaders(
        HttpRequestMessage request,
        string accessToken)
    {
        request.Headers.Add(
            "Client-Id",
            _options.ClientId
        );

        request.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                accessToken
            );
    }

    // ============================================================
    // Модели значков
    // ============================================================

    public record BadgeSet(
        string SetId,
        BadgeVersion[] Versions
    );

    public record BadgeVersion(
        string Id,
        string? ImageUrl1x,
        string? ImageUrl2x,
        string? ImageUrl4x
    );
}
