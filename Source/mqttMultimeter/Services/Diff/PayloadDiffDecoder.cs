using System.Text;
using mqttMultimeter.Controls;
using mqttMultimeter.Services.Scripting;
using MQTTnet;

namespace mqttMultimeter.Services.Diff;

public sealed record DecodedPayloadForDiff(
    string Text,
    byte[] RawBytes,
    string DetectedFormat,
    bool IsJson,
    bool IsBinary,
    string? Warning = null);

public static class PayloadDiffDecoder
{
    public static DecodedPayloadForDiff Decode(
        byte[]? rawPayload,
        MqttApplicationMessage? message,
        string formatName,
        bool unwrapBase64)
    {
        var buffer = rawPayload ?? [];

        if (unwrapBase64 && buffer.Length > 0)
        {
            try
            {
                buffer = Convert.FromBase64String(Encoding.ASCII.GetString(buffer));
            }
            catch
            {
                // Keep original bytes if payload is not valid Base64.
            }
        }

        var normalizedFormat = string.IsNullOrWhiteSpace(formatName) ? "Auto" : formatName;
        var effectiveFormat = normalizedFormat;

        if (string.Equals(normalizedFormat, "Auto", StringComparison.Ordinal))
        {
            var autoScript = ScriptHookService.Current?.TryAutoDecodePayload(buffer, message);
            if (autoScript is { } match)
            {
                var scriptText = match.Result.IsSuccess
                    ? match.Result.FormattedText ?? string.Empty
                    : match.Result.ErrorMessage ?? "Script decoder failed.";

                return new DecodedPayloadForDiff(
                    scriptText,
                    buffer,
                    $"Script: {match.Decoder.Name}",
                    match.Result.IsSuccess && match.Result.IsJson,
                    IsBinary: false,
                    Warning: match.Result.IsSuccess ? null : match.Result.ErrorMessage);
            }

            effectiveFormat = BufferFormatDetector.DetectBestFormat(buffer);
        }
        else if (normalizedFormat.StartsWith("Script: ", StringComparison.Ordinal))
        {
            var decoderName = normalizedFormat["Script: ".Length..];
            var decoder = ScriptHookService.Current?
                .GetEnabledHooks(ScriptHookType.PayloadDecoder)
                .FirstOrDefault(d => string.Equals(d.Name, decoderName, StringComparison.Ordinal));

            if (decoder is not null)
            {
                var result = ScriptHookService.Current!.DecodeWithScript(decoder.Id, buffer, message);
                return new DecodedPayloadForDiff(
                    result.IsSuccess ? result.FormattedText ?? string.Empty : result.ErrorMessage ?? "Script decoder failed.",
                    buffer,
                    normalizedFormat,
                    result.IsSuccess && result.IsJson,
                    IsBinary: false,
                    Warning: result.IsSuccess ? null : result.ErrorMessage);
            }
        }

        if (string.Equals(effectiveFormat, "RAW", StringComparison.Ordinal) ||
            string.Equals(effectiveFormat, "Picture", StringComparison.Ordinal))
        {
            return new DecodedPayloadForDiff(
                string.Empty,
                buffer,
                effectiveFormat,
                IsJson: false,
                IsBinary: true);
        }

        var converter = BuiltInBufferConverters.All
            .FirstOrDefault(c => string.Equals(c.Name, effectiveFormat, StringComparison.Ordinal))
            ?? BuiltInBufferConverters.All.First(c => string.Equals(c.Name, "UTF-8", StringComparison.Ordinal));

        try
        {
            var text = buffer.Length == 0 ? string.Empty : converter.Convert(buffer);
            var isJson = IsJsonFormat(converter.Name);
            return new DecodedPayloadForDiff(
                text,
                buffer,
                converter.Name,
                isJson,
                IsBinary: false);
        }
        catch (Exception ex)
        {
            var fallbackText = Encoding.UTF8.GetString(buffer);
            return new DecodedPayloadForDiff(
                fallbackText,
                buffer,
                "UTF-8",
                IsJson: false,
                IsBinary: false,
                Warning: $"Failed to decode as {converter.Name}: {ex.Message}");
        }
    }

    static bool IsJsonFormat(string formatName) =>
        string.Equals(formatName, "JSON", StringComparison.Ordinal) ||
        string.Equals(formatName, "MessagePack as JSON", StringComparison.Ordinal) ||
        string.Equals(formatName, "Sparkplug B", StringComparison.Ordinal);
}
