using System.Globalization;
using System.Text;
using System.Text.Json;

namespace mqttMultimeter.Services.Mqtt.Auth;

public enum JwtValidityStatus
{
    Valid,
    ExpiringSoon,
    Expired,
    NotYetValid,
    NoExpiry
}

public sealed record JwtClaimEntry(string Name, string Value, string Section);

/// <summary>
/// Read-only decoded JWT header and payload claims.
/// Intentionally never stores or exposes the raw token or cryptographic signature.
/// </summary>
public sealed class JwtInspectionResult
{
    public required string Algorithm { get; init; }

    public required string TokenType { get; init; }

    public required string KeyId { get; init; }

    public required bool HasSignature { get; init; }

    public required string Issuer { get; init; }

    public required string Subject { get; init; }

    public required IReadOnlyList<string> Audiences { get; init; }

    public required string JwtId { get; init; }

    public DateTimeOffset? IssuedAtUtc { get; init; }

    public DateTimeOffset? NotBeforeUtc { get; init; }

    public DateTimeOffset? ExpiresAtUtc { get; init; }

    public required IReadOnlyList<string> Scopes { get; init; }

    public required IReadOnlyList<string> Roles { get; init; }

    public required IReadOnlyList<JwtClaimEntry> HeaderClaims { get; init; }

    public required IReadOnlyList<JwtClaimEntry> PayloadClaims { get; init; }

    public required string FormattedHeaderJson { get; init; }

    public required string FormattedPayloadJson { get; init; }

    public string AudiencesDisplay => Audiences.Count > 0 ? string.Join(", ", Audiences) : "—";

    public string ScopesDisplay => Scopes.Count > 0 ? string.Join(", ", Scopes) : "—";

    public string RolesDisplay => Roles.Count > 0 ? string.Join(", ", Roles) : "—";

    public JwtValidityStatus GetValidityStatus(DateTimeOffset nowUtc, TimeSpan? expiringSoonThreshold = null)
    {
        var threshold = expiringSoonThreshold ?? TimeSpan.FromMinutes(2);

        if (NotBeforeUtc.HasValue && nowUtc < NotBeforeUtc.Value)
        {
            return JwtValidityStatus.NotYetValid;
        }

        if (!ExpiresAtUtc.HasValue)
        {
            return JwtValidityStatus.NoExpiry;
        }

        var remaining = ExpiresAtUtc.Value - nowUtc;
        if (remaining <= TimeSpan.Zero)
        {
            return JwtValidityStatus.Expired;
        }

        return remaining <= threshold
            ? JwtValidityStatus.ExpiringSoon
            : JwtValidityStatus.Valid;
    }

    public string FormatExpiryCountdown(DateTimeOffset nowUtc)
    {
        if (!ExpiresAtUtc.HasValue)
        {
            return "No expiry claim (exp)";
        }

        var remaining = ExpiresAtUtc.Value - nowUtc;
        if (remaining <= TimeSpan.Zero)
        {
            var elapsed = -remaining;
            return $"Expired {FormatDuration(elapsed)} ago";
        }

        return $"Expires in {FormatDuration(remaining)}";
    }

    internal static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalDays >= 1)
        {
            return $"{(int)duration.TotalDays}d {duration.Hours}h {duration.Minutes}m";
        }

        if (duration.TotalHours >= 1)
        {
            return $"{(int)duration.TotalHours}h {duration.Minutes}m {duration.Seconds}s";
        }

        if (duration.TotalMinutes >= 1)
        {
            return $"{(int)duration.TotalMinutes}m {duration.Seconds}s";
        }

        return $"{Math.Max(0, (int)Math.Ceiling(duration.TotalSeconds))}s";
    }
}

public static class JwtTokenInspector
{
    static readonly JsonSerializerOptions PrettyJsonOptions = new()
    {
        WriteIndented = true
    };

    public static bool TryInspect(string? rawToken, out JwtInspectionResult? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return false;
        }

        var trimmed = rawToken.Trim();
        if (trimmed.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[7..].Trim();
        }

        var segments = trimmed.Split('.');
        if (segments.Length != 3 || string.IsNullOrEmpty(segments[0]) || string.IsNullOrEmpty(segments[1]))
        {
            return false;
        }

        if (!TryDecodeBase64UrlUtf8(segments[0], out var headerJson) ||
            !TryDecodeBase64UrlUtf8(segments[1], out var payloadJson))
        {
            return false;
        }

        try
        {
            using var headerDoc = JsonDocument.Parse(headerJson);
            using var payloadDoc = JsonDocument.Parse(payloadJson);

            if (headerDoc.RootElement.ValueKind != JsonValueKind.Object ||
                payloadDoc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            var header = headerDoc.RootElement;
            var payload = payloadDoc.RootElement;

            var headerClaims = ExtractClaims(header, "Header");
            var payloadClaims = ExtractClaims(payload, "Payload");

            result = new JwtInspectionResult
            {
                Algorithm = GetStringClaim(header, "alg") ?? "—",
                TokenType = GetStringClaim(header, "typ") ?? "JWT",
                KeyId = GetStringClaim(header, "kid") ?? "—",
                HasSignature = !string.IsNullOrEmpty(segments[2]),
                Issuer = GetStringClaim(payload, "iss") ?? "—",
                Subject = GetStringClaim(payload, "sub") ?? "—",
                Audiences = ExtractStringList(payload, "aud"),
                JwtId = GetStringClaim(payload, "jti") ?? "—",
                IssuedAtUtc = GetUnixTimeClaim(payload, "iat"),
                NotBeforeUtc = GetUnixTimeClaim(payload, "nbf"),
                ExpiresAtUtc = GetUnixTimeClaim(payload, "exp"),
                Scopes = ExtractScopes(payload),
                Roles = ExtractRoles(payload),
                HeaderClaims = headerClaims,
                PayloadClaims = payloadClaims,
                FormattedHeaderJson = JsonSerializer.Serialize(header, PrettyJsonOptions),
                FormattedPayloadJson = JsonSerializer.Serialize(payload, PrettyJsonOptions)
            };

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    static bool TryDecodeBase64UrlUtf8(string segment, out string decoded)
    {
        decoded = string.Empty;
        try
        {
            var padded = segment.Replace('-', '+').Replace('_', '/');
            var mod = padded.Length % 4;
            if (mod == 2)
            {
                padded += "==";
            }
            else if (mod == 3)
            {
                padded += "=";
            }
            else if (mod == 1)
            {
                return false;
            }

            var bytes = Convert.FromBase64String(padded);
            decoded = Encoding.UTF8.GetString(bytes);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    static string? GetStringClaim(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var prop))
        {
            return null;
        }

        return prop.ValueKind == JsonValueKind.String ? prop.GetString() : prop.ToString();
    }

    static DateTimeOffset? GetUnixTimeClaim(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var prop))
        {
            return null;
        }

        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt64(out var seconds))
        {
            return SafeFromUnixTimeSeconds(seconds);
        }

        if (prop.ValueKind == JsonValueKind.String &&
            long.TryParse(prop.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return SafeFromUnixTimeSeconds(parsed);
        }

        return null;
    }

    static DateTimeOffset? SafeFromUnixTimeSeconds(long seconds)
    {
        try
        {
            return DateTimeOffset.FromUnixTimeSeconds(seconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    static List<string> ExtractStringList(JsonElement obj, string name)
    {
        var values = new List<string>();
        if (!obj.TryGetProperty(name, out var prop))
        {
            return values;
        }

        if (prop.ValueKind == JsonValueKind.String)
        {
            var value = prop.GetString();
            if (!string.IsNullOrWhiteSpace(value))
            {
                values.Add(value);
            }
        }
        else if (prop.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in prop.EnumerateArray())
            {
                var text = item.ValueKind == JsonValueKind.String ? item.GetString() : item.ToString();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    values.Add(text);
                }
            }
        }

        return values;
    }

    static List<string> ExtractScopes(JsonElement payload)
    {
        var scopes = new List<string>();

        if (payload.TryGetProperty("scope", out var scopeProp))
        {
            AddScopeValues(scopeProp, scopes);
        }

        if (payload.TryGetProperty("scp", out var scpProp))
        {
            AddScopeValues(scpProp, scopes);
        }

        return scopes.Distinct(StringComparer.Ordinal).ToList();
    }

    static void AddScopeValues(JsonElement element, List<string> target)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            var text = element.GetString();
            if (!string.IsNullOrWhiteSpace(text))
            {
                foreach (var part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    target.Add(part);
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                {
                    target.Add(item.GetString()!);
                }
            }
        }
    }

    static List<string> ExtractRoles(JsonElement payload)
    {
        var roles = new List<string>();

        foreach (var claimName in new[] { "roles", "role", "groups", "permissions" })
        {
            roles.AddRange(ExtractStringList(payload, claimName));
        }

        // Keycloak realm_access.roles convention
        if (payload.TryGetProperty("realm_access", out var realmAccess) &&
            realmAccess.ValueKind == JsonValueKind.Object)
        {
            roles.AddRange(ExtractStringList(realmAccess, "roles"));
        }

        return roles.Distinct(StringComparer.Ordinal).ToList();
    }

    static List<JwtClaimEntry> ExtractClaims(JsonElement obj, string section)
    {
        var entries = new List<JwtClaimEntry>();
        foreach (var prop in obj.EnumerateObject())
        {
            var formattedValue = prop.Name is "exp" or "iat" or "nbf" or "auth_time"
                ? FormatTimestampClaim(prop.Value)
                : FormatClaimValue(prop.Value);

            entries.Add(new JwtClaimEntry(prop.Name, formattedValue, section));
        }

        return entries;
    }

    static string FormatTimestampClaim(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var seconds))
        {
            var dto = SafeFromUnixTimeSeconds(seconds);
            if (dto.HasValue)
            {
                return $"{dto.Value:yyyy-MM-dd HH:mm:ss 'UTC'} ({seconds})";
            }
        }

        return FormatClaimValue(element);
    }

    static string FormatClaimValue(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Array => string.Join(", ", element.EnumerateArray().Select(FormatClaimValue)),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null => "null",
        _ => element.GetRawText()
    };
}
