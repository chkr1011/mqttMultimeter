using mqttMultimeter.Pages.Scripts.Sandbox;
using mqttMultimeter.Services.Scripting;
using ReactiveUI;

namespace mqttMultimeter.Pages.Scripts;

public sealed partial class ScriptItemViewModel
{
    public string TestPreviewOutput
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public int SelectedOutputTabIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string SampleTopic
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "sensors/demo/telemetry";

    public string SamplePayload
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = """{"temperature": 21.5}""";

    public bool SampleIsHex
    {
        get;
        set
        {
            if (field != value)
            {
                this.RaiseAndSetIfChanged(ref field, value);
                this.RaisePropertyChanged(nameof(SampleIsText));
            }
        }
    }

    public bool SampleIsText
    {
        get => !SampleIsHex;
        set
        {
            if (value)
            {
                SampleIsHex = false;
            }
        }
    }

    public string SampleResponseTopic
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    async Task RunHookSandboxTestAsync(CancellationToken cancellationToken)
    {
        ScriptMqttMessage sampleMessage;
        try
        {
            sampleMessage = ScriptSandboxSampleBuilder.BuildSampleMessage(
                SampleTopic,
                SamplePayload,
                SampleIsHex,
                SampleResponseTopic);
        }
        catch (Exception parseEx)
        {
            var err = $"Invalid sample input: {parseEx.Message}";
            AppendConsoleLine($"[ERROR] {err}");
            TestPreviewOutput = err;
            SelectedOutputTabIndex = 1;
            SetExecutionBadge("Error", null, isSuccess: false, isError: true);
            return;
        }

        AppendConsoleLine($"--- Testing {SelectedHookType.DisplayName} on '{sampleMessage.Topic}' ({sampleMessage.PayloadBytes.Length} bytes) ---");

        switch (HookType)
        {
            case ScriptHookType.PayloadDecoder:
            {
                var res = OwnerPage.TestDecodePayload(Code, sampleMessage, PostConsoleLineFromWorker);
                SelectedOutputTabIndex = 1;
                if (!res.IsSuccess)
                {
                    TestPreviewOutput = res.ErrorMessage ?? "Decoder failed.";
                    SetExecutionBadge("Error", res.Duration, isSuccess: false, isError: true);
                }
                else if (!res.Handled)
                {
                    TestPreviewOutput = "(Script returned null/undefined — payload passes through to built-in format detection)";
                    SetExecutionBadge("Pass-Through", res.Duration, isSuccess: true, isError: false);
                }
                else
                {
                    TestPreviewOutput = res.FormattedText ?? string.Empty;
                    SetExecutionBadge("Success", res.Duration, isSuccess: true, isError: false);
                }

                break;
            }

            case ScriptHookType.PublishPreProcessor:
            {
                var res = OwnerPage.TestPreProcessPublish(Code, sampleMessage, PostConsoleLineFromWorker);
                SelectedOutputTabIndex = 1;
                if (!res.IsSuccess)
                {
                    TestPreviewOutput = res.ErrorMessage ?? "Pre-processor failed.";
                    SetExecutionBadge("Error", res.Duration, isSuccess: false, isError: true);
                }
                else if (res.IsCanceled)
                {
                    TestPreviewOutput = "(Publish was canceled by pre-processor script)";
                    SetExecutionBadge("Canceled", res.Duration, isSuccess: true, isError: false);
                }
                else
                {
                    TestPreviewOutput = ScriptSandboxSampleBuilder.FormatPreProcessorPreview(res.Message);
                    SetExecutionBadge("Success", res.Duration, isSuccess: true, isError: false);
                }

                break;
            }

            case ScriptHookType.AutoResponder:
            {
                var sandboxAdapter = new SandboxCaptureClientAdapter();
                var res = await OwnerPage.TestAutoResponderAsync(
                    Code,
                    sampleMessage,
                    sandboxAdapter,
                    PostConsoleLineFromWorker,
                    cancellationToken);

                SelectedOutputTabIndex = 1;
                if (!res.IsSuccess)
                {
                    TestPreviewOutput = res.ErrorMessage ?? "Auto-responder failed.";
                    SetExecutionBadge("Error", res.Duration, isSuccess: false, isError: true);
                }
                else
                {
                    var allReplies = sandboxAdapter.CapturedPublishes.Concat(res.Replies).ToList();
                    TestPreviewOutput = allReplies.Count == 0
                        ? "(No reply messages generated for this sample input)"
                        : ScriptSandboxSampleBuilder.FormatAutoResponderReplies(allReplies);

                    SetExecutionBadge("Success", res.Duration, isSuccess: true, isError: false);
                }

                break;
            }
        }
    }
}
