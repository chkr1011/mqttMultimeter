using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Mqtt.Auth;

public sealed record EnhancedAuthStepResult(
    byte[]? ResponseData,
    bool ShouldSendResponse,
    bool IsComplete,
    string? DiagnosticMessage = null);

public interface IEnhancedAuthSession : IDisposable
{
    string MethodName { get; }

    bool SendInitialDataInConnect { get; }

    byte[]? CreateInitialData();

    EnhancedAuthStepResult ProcessServerChallenge(
        ReadOnlySpan<byte> serverData,
        MqttAuthenticateReasonCode reasonCode,
        string? reasonString);

    void VerifyConnectResult(MqttClientConnectResult connectResult);
}
