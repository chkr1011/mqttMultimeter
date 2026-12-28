using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace mqttMultimeter.Services.Mqtt.Auth;

public enum OAuth2GrantType
{
    None = 0,
    ClientCredentials = 1,
    Password = 2,
    StaticToken = 3
}

public enum OAuth2TokenTarget
{
    MqttPassword = 0,
    OAuthBearerEnhancedAuth = 1,
    JwtEnhancedAuth = 2,
    WebSocketAuthorizationHeader = 3
}

public enum OAuth2ClientAuthMethod
{
    ClientSecretBasic = 0,
    ClientSecretPost = 1
}

public sealed record OAuth2TokenRequest(
    OAuth2GrantType GrantType,
    string TokenEndpoint,
    string ClientId,
    string ClientSecret,
    string Scope,
    string Audience,
    string UserName,
    string Password,
    string StaticToken,
    OAuth2ClientAuthMethod ClientAuthMethod = OAuth2ClientAuthMethod.ClientSecretBasic,
    int RefreshLeadSeconds = 60);

public sealed record OAuth2TokenSnapshot(
    string AccessToken,
    string TokenType,
    DateTimeOffset AcquiredAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    string? Scope,
    JwtInspectionResult? JwtInspection,
    string? RefreshToken = null)
{
    public bool IsExpired(DateTimeOffset nowUtc, TimeSpan? leadTime = null)
    {
        if (!ExpiresAtUtc.HasValue)
        {
            return false;
        }

        var margin = leadTime ?? TimeSpan.Zero;
        return nowUtc >= ExpiresAtUtc.Value - margin;
    }
}

public interface IOAuth2TokenService : IDisposable
{
    Task<OAuth2TokenSnapshot> GetOrAcquireTokenAsync(
        Guid connectionId,
        OAuth2TokenRequest request,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default);

    OAuth2TokenSnapshot? GetCachedToken(Guid connectionId);

    void InvalidateToken(Guid connectionId);
}

/// <summary>
/// Acquires and caches OAuth2/JWT tokens strictly in memory (never written to disk).
/// </summary>
public sealed class OAuth2TokenService : IOAuth2TokenService
{
    readonly HttpClient _httpClient;
    readonly bool _ownsHttpClient;
    readonly Func<DateTimeOffset> _utcNow;
    readonly ConcurrentDictionary<Guid, CacheEntry> _cache = new();

    public OAuth2TokenService(HttpClient? httpClient = null, Func<DateTimeOffset>? utcNow = null)
    {
        if (httpClient is null)
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(30)
            };
            _ownsHttpClient = true;
        }
        else
        {
            _httpClient = httpClient;
            _ownsHttpClient = false;
        }

        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    public OAuth2TokenSnapshot? GetCachedToken(Guid connectionId)
    {
        return _cache.TryGetValue(connectionId, out var entry) ? entry.Snapshot : null;
    }

    public void InvalidateToken(Guid connectionId)
    {
        _cache.TryRemove(connectionId, out _);
    }

    public async Task<OAuth2TokenSnapshot> GetOrAcquireTokenAsync(
        Guid connectionId,
        OAuth2TokenRequest request,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = _utcNow();
        var requestFingerprint = ComputeRequestFingerprint(request);

        if (request.GrantType == OAuth2GrantType.StaticToken)
        {
            if (string.IsNullOrWhiteSpace(request.StaticToken))
            {
                throw new AuthenticationException("Static JWT / Bearer token is empty.");
            }

            var token = request.StaticToken.Trim();
            JwtTokenInspector.TryInspect(token, out var inspection);
            var snapshot = new OAuth2TokenSnapshot(
                AccessToken: token,
                TokenType: "Bearer",
                AcquiredAtUtc: now,
                ExpiresAtUtc: inspection?.ExpiresAtUtc,
                Scope: inspection is { Scopes.Count: > 0 } ? string.Join(' ', inspection.Scopes) : null,
                JwtInspection: inspection);

            _cache[connectionId] = new CacheEntry(requestFingerprint, snapshot);
            return snapshot;
        }

        if (request.GrantType == OAuth2GrantType.None)
        {
            throw new InvalidOperationException("OAuth2 token helper is disabled.");
        }

        var leadTime = TimeSpan.FromSeconds(Math.Clamp(request.RefreshLeadSeconds, 0, 3600));
        string? refreshToken = null;

        if (_cache.TryGetValue(connectionId, out var existing) &&
            string.Equals(existing.RequestFingerprint, requestFingerprint, StringComparison.Ordinal))
        {
            if (!forceRefresh && !existing.Snapshot.IsExpired(now, leadTime))
            {
                return existing.Snapshot;
            }

            refreshToken = existing.Snapshot.RefreshToken;
        }

        if (!Uri.TryCreate(request.TokenEndpoint?.Trim(), UriKind.Absolute, out var endpointUri) ||
            (endpointUri.Scheme != Uri.UriSchemeHttps && endpointUri.Scheme != Uri.UriSchemeHttp))
        {
            throw new AuthenticationException("OAuth2 token endpoint must be a valid http:// or https:// URL.");
        }

        OAuth2TokenSnapshot acquired;
        if (!string.IsNullOrEmpty(refreshToken))
        {
            try
            {
                acquired = await ExecuteTokenRequestAsync(endpointUri, request, refreshToken, cancellationToken).ConfigureAwait(false);
            }
            catch (AuthenticationException)
            {
                // Refresh token may have expired; fall back to primary grant.
                acquired = await ExecuteTokenRequestAsync(endpointUri, request, refreshToken: null, cancellationToken).ConfigureAwait(false);
            }
        }
        else
        {
            acquired = await ExecuteTokenRequestAsync(endpointUri, request, refreshToken: null, cancellationToken).ConfigureAwait(false);
        }

        _cache[connectionId] = new CacheEntry(requestFingerprint, acquired);
        return acquired;
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }

    async Task<OAuth2TokenSnapshot> ExecuteTokenRequestAsync(
        Uri endpointUri,
        OAuth2TokenRequest request,
        string? refreshToken,
        CancellationToken cancellationToken)
    {
        var formFields = new List<KeyValuePair<string, string>>();

        if (!string.IsNullOrEmpty(refreshToken))
        {
            formFields.Add(new KeyValuePair<string, string>("grant_type", "refresh_token"));
            formFields.Add(new KeyValuePair<string, string>("refresh_token", refreshToken));
        }
        else if (request.GrantType == OAuth2GrantType.ClientCredentials)
        {
            formFields.Add(new KeyValuePair<string, string>("grant_type", "client_credentials"));
        }
        else if (request.GrantType == OAuth2GrantType.Password)
        {
            if (string.IsNullOrWhiteSpace(request.UserName))
            {
                throw new AuthenticationException("OAuth2 Resource Owner Password grant requires a username.");
            }

            formFields.Add(new KeyValuePair<string, string>("grant_type", "password"));
            formFields.Add(new KeyValuePair<string, string>("username", request.UserName));
            formFields.Add(new KeyValuePair<string, string>("password", request.Password ?? string.Empty));
        }

        if (!string.IsNullOrWhiteSpace(request.Scope))
        {
            formFields.Add(new KeyValuePair<string, string>("scope", request.Scope.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(request.Audience))
        {
            formFields.Add(new KeyValuePair<string, string>("audience", request.Audience.Trim()));
        }

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpointUri);
        httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        var hasClientId = !string.IsNullOrWhiteSpace(request.ClientId);
        var hasClientSecret = !string.IsNullOrEmpty(request.ClientSecret);

        if (request.ClientAuthMethod == OAuth2ClientAuthMethod.ClientSecretBasic && hasClientId && hasClientSecret)
        {
            var encodedId = Uri.EscapeDataString(request.ClientId.Trim());
            var encodedSecret = Uri.EscapeDataString(request.ClientSecret);
            var basicToken = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{encodedId}:{encodedSecret}"));
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Basic", basicToken);
        }
        else
        {
            if (hasClientId)
            {
                formFields.Add(new KeyValuePair<string, string>("client_id", request.ClientId.Trim()));
            }

            if (hasClientSecret)
            {
                formFields.Add(new KeyValuePair<string, string>("client_secret", request.ClientSecret));
            }
        }

        httpRequest.Content = new FormUrlEncodedContent(formFields);

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new AuthenticationException($"Failed to reach OAuth2 token endpoint '{endpointUri.Host}': {ex.Message}", ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var detail = ExtractOAuthErrorDescription(body);
                throw new AuthenticationException(
                    $"OAuth2 token request failed with HTTP {(int)response.StatusCode} ({response.ReasonPhrase}){detail}");
            }

            return ParseTokenResponse(body, _utcNow());
        }
    }

    static OAuth2TokenSnapshot ParseTokenResponse(string jsonBody, DateTimeOffset nowUtc)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonBody);
            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("access_token", out var accessTokenProp) ||
                accessTokenProp.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(accessTokenProp.GetString()))
            {
                throw new AuthenticationException("OAuth2 token endpoint response did not include a valid 'access_token'.");
            }

            var accessToken = accessTokenProp.GetString()!.Trim();
            var tokenType = root.TryGetProperty("token_type", out var tokenTypeProp) && tokenTypeProp.ValueKind == JsonValueKind.String
                ? tokenTypeProp.GetString()!
                : "Bearer";

            var scope = root.TryGetProperty("scope", out var scopeProp) && scopeProp.ValueKind == JsonValueKind.String
                ? scopeProp.GetString()
                : null;

            var refreshToken = root.TryGetProperty("refresh_token", out var refreshProp) && refreshProp.ValueKind == JsonValueKind.String
                ? refreshProp.GetString()
                : null;

            DateTimeOffset? expiresAtUtc = null;
            if (root.TryGetProperty("expires_in", out var expiresInProp))
            {
                if (expiresInProp.ValueKind == JsonValueKind.Number && expiresInProp.TryGetDouble(out var seconds) && seconds > 0)
                {
                    expiresAtUtc = nowUtc.AddSeconds(seconds);
                }
                else if (expiresInProp.ValueKind == JsonValueKind.String && double.TryParse(expiresInProp.GetString(), out var parsedSeconds) && parsedSeconds > 0)
                {
                    expiresAtUtc = nowUtc.AddSeconds(parsedSeconds);
                }
            }

            JwtTokenInspector.TryInspect(accessToken, out var jwtInspection);
            expiresAtUtc ??= jwtInspection?.ExpiresAtUtc;

            return new OAuth2TokenSnapshot(
                AccessToken: accessToken,
                TokenType: tokenType,
                AcquiredAtUtc: nowUtc,
                ExpiresAtUtc: expiresAtUtc,
                Scope: scope,
                JwtInspection: jwtInspection,
                RefreshToken: refreshToken);
        }
        catch (JsonException ex)
        {
            throw new AuthenticationException("OAuth2 token endpoint returned invalid JSON.", ex);
        }
    }

    static string ExtractOAuthErrorDescription(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return ".";
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                var error = doc.RootElement.TryGetProperty("error", out var errProp) ? errProp.GetString() : null;
                var desc = doc.RootElement.TryGetProperty("error_description", out var descProp) ? descProp.GetString() : null;

                if (!string.IsNullOrWhiteSpace(error) && !string.IsNullOrWhiteSpace(desc))
                {
                    return $": {error} — {desc}";
                }

                if (!string.IsNullOrWhiteSpace(error))
                {
                    return $": {error}";
                }

                if (!string.IsNullOrWhiteSpace(desc))
                {
                    return $": {desc}";
                }
            }
        }
        catch (JsonException)
        {
            // Ignore non-JSON error body; avoid leaking raw response payloads.
        }

        return ".";
    }

    static string ComputeRequestFingerprint(OAuth2TokenRequest request)
    {
        var input = string.Join('\0',
            request.GrantType.ToString(),
            request.TokenEndpoint ?? string.Empty,
            request.ClientId ?? string.Empty,
            request.ClientSecret ?? string.Empty,
            request.Scope ?? string.Empty,
            request.Audience ?? string.Empty,
            request.UserName ?? string.Empty,
            request.Password ?? string.Empty,
            request.ClientAuthMethod.ToString());

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash);
    }

    sealed record CacheEntry(string RequestFingerprint, OAuth2TokenSnapshot Snapshot);
}
