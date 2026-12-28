using Microsoft.Extensions.Logging;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Mqtt.Auth;

/// <summary>
/// Monitors OAuth2/JWT token expiry on an active MQTT 5.0 connection and proactively triggers
/// MQTT 5.0 re-authentication (AUTH with ReasonCode 0x19 ReAuthenticate) before the token expires.
/// </summary>
public static class OAuth2ProactiveReAuthMonitor
{
    static readonly TimeSpan MinimumDelay = TimeSpan.FromSeconds(5);

    public static async Task RunAsync(
        Func<bool> isConnected,
        Func<MqttEnhancedAuthenticationExchangeData, CancellationToken, Task> sendReAuthAsync,
        Func<CancellationToken, Task<OAuth2TokenSnapshot>> acquireFreshTokenAsync,
        Func<OAuth2TokenSnapshot, byte[]> buildReAuthData,
        OAuth2TokenSnapshot initialToken,
        TimeSpan refreshLeadTime,
        Action<OAuth2TokenSnapshot> onTokenRefreshed,
        Action<Exception>? onRefreshFailed,
        ILogger logger,
        CancellationToken cancellationToken,
        Func<DateTimeOffset>? utcNow = null)
    {
        var nowProvider = utcNow ?? (() => DateTimeOffset.UtcNow);
        var currentToken = initialToken;

        while (!cancellationToken.IsCancellationRequested && isConnected())
        {
            if (!currentToken.ExpiresAtUtc.HasValue)
            {
                return;
            }

            var delay = CalculateDelayUntilRefresh(nowProvider(), currentToken.ExpiresAtUtc.Value, refreshLeadTime);
            try
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (cancellationToken.IsCancellationRequested || !isConnected())
            {
                return;
            }

            try
            {
                var freshToken = await acquireFreshTokenAsync(cancellationToken).ConfigureAwait(false);
                var authData = buildReAuthData(freshToken);

                await sendReAuthAsync(
                    new MqttEnhancedAuthenticationExchangeData
                    {
                        ReasonCode = MqttAuthenticateReasonCode.ReAuthenticate,
                        AuthenticationData = authData
                    },
                    cancellationToken).ConfigureAwait(false);

                currentToken = freshToken;
                onTokenRefreshed(freshToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Proactive MQTT 5.0 OAuth2/JWT re-authentication failed.");
                onRefreshFailed?.Invoke(ex);

                // Back off before retrying so a failing token endpoint does not spin tightly.
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    internal static TimeSpan CalculateDelayUntilRefresh(
        DateTimeOffset nowUtc,
        DateTimeOffset expiresAtUtc,
        TimeSpan refreshLeadTime)
    {
        var remaining = expiresAtUtc - nowUtc;
        if (remaining <= TimeSpan.Zero)
        {
            return MinimumDelay;
        }

        // If the remaining lifetime is shorter than or close to the configured lead time,
        // refresh at half the remaining lifetime (minimum 5s) so short-lived test tokens still refresh cleanly.
        var targetDelay = remaining > refreshLeadTime
            ? remaining - refreshLeadTime
            : TimeSpan.FromTicks(remaining.Ticks / 2);

        return targetDelay < MinimumDelay ? MinimumDelay : targetDelay;
    }
}
