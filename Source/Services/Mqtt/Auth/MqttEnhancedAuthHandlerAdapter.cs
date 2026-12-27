using System.Security.Authentication;
using MQTTnet;

namespace mqttMultimeter.Services.Mqtt.Auth;

public sealed class MqttEnhancedAuthHandlerAdapter(IEnhancedAuthSession session) : IMqttEnhancedAuthenticationHandler
{
    readonly IEnhancedAuthSession _session = session ?? throw new ArgumentNullException(nameof(session));

    public IEnhancedAuthSession Session => _session;

    public async Task HandleEnhancedAuthenticationAsync(MqttEnhancedAuthenticationEventArgs eventArgs)
    {
        ArgumentNullException.ThrowIfNull(eventArgs);

        if (!string.IsNullOrEmpty(eventArgs.AuthenticationMethod) &&
            !string.Equals(eventArgs.AuthenticationMethod, _session.MethodName, StringComparison.OrdinalIgnoreCase))
        {
            throw new AuthenticationException(
                $"Broker returned unexpected authentication method '{eventArgs.AuthenticationMethod}' (expected '{_session.MethodName}').");
        }

        var stepResult = _session.ProcessServerChallenge(
            eventArgs.AuthenticationData ?? ReadOnlySpan<byte>.Empty,
            eventArgs.ReasonCode,
            eventArgs.ReasonString);

        if (!stepResult.ShouldSendResponse)
        {
            return;
        }

        var sendOptions = new SendMqttEnhancedAuthenticationDataOptions
        {
            Data = stepResult.ResponseData ?? []
        };

        await eventArgs.SendAsync(sendOptions, eventArgs.CancellationToken).ConfigureAwait(false);
    }
}
