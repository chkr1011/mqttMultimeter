using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Scripts.Completion;
using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Tests.Pages.Scripts;

[TestClass]
public sealed class JavaScriptCompletionProviderTests
{
    [TestMethod]
    public void GetCompletions_ClientDot_ReturnsWorkflowClientMembersAndExcludesInPayloadDecoder()
    {
        const string code = "await client.";
        var workflowRes = JavaScriptCompletionProvider.GetCompletions(
            code,
            code.Length,
            ScriptHookType.Workflow,
            explicitTrigger: true);

        Assert.IsTrue(workflowRes.HasItems);
        Assert.IsTrue(workflowRes.Items.Any(i => i.Label == "connect" && i.InsertText == "connect(\"\")" && i.CursorOffsetFromEnd == 2));
        Assert.IsTrue(workflowRes.Items.Any(i => i.Label == "waitForMessage"));
        Assert.IsTrue(workflowRes.Items.Any(i => i.Label == "publishItem"));

        var decoderRes = JavaScriptCompletionProvider.GetCompletions(
            "client.",
            7,
            ScriptHookType.PayloadDecoder,
            explicitTrigger: true);

        Assert.IsFalse(decoderRes.HasItems);
    }

    [TestMethod]
    public void GetCompletions_LiveProfileAndStateArguments_SuggestsMatchingEntriesWithoutDuplicateQuotes()
    {
        var context = new ScriptCompletionContext
        {
            ConnectionNames = ["Home Assistant", "Local Mosquitto"],
            PublishItemNames = ["Restart Zigbee Bridge"],
            SubscriptionItemNames = ["All Sensors"],
            StateKeys = ["publishSequence", "switch:01:on"]
        };

        // Case A: Caret is between existing quotes `client.connect("Ho|")`
        const string quotedCode = "await client.connect(\"Ho\")";
        var caretInsideQuotes = quotedCode.IndexOf("Ho", System.StringComparison.Ordinal) + 2;

        var connRes = JavaScriptCompletionProvider.GetCompletions(
            quotedCode,
            caretInsideQuotes,
            ScriptHookType.Workflow,
            context,
            explicitTrigger: true);

        Assert.HasCount(1, connRes.Items);
        Assert.AreEqual("Home Assistant", connRes.Items[0].Label);
        // Should NOT append a second closing quote because one already exists at caretOffset!
        Assert.AreEqual("Home Assistant", connRes.Items[0].InsertText);
        Assert.AreEqual(2, connRes.ReplaceLength);

        // Case B: Caret is right after opening parenthesis `client.publishItem(|`
        const string unquotedCode = "await client.publishItem(";
        var pubRes = JavaScriptCompletionProvider.GetCompletions(
            unquotedCode,
            unquotedCode.Length,
            ScriptHookType.Workflow,
            context,
            explicitTrigger: true);

        Assert.HasCount(1, pubRes.Items);
        Assert.AreEqual("\"Restart Zigbee Bridge\"", pubRes.Items[0].InsertText);

        // Case C: Session store key completion inside `state.get("pub|`
        const string stateCode = "state.get(\"pub";
        var stateRes = JavaScriptCompletionProvider.GetCompletions(
            stateCode,
            stateCode.Length,
            ScriptHookType.PayloadDecoder,
            context,
            explicitTrigger: true);

        Assert.HasCount(1, stateRes.Items);
        Assert.AreEqual("publishSequence\"", stateRes.Items[0].InsertText);
    }

    [TestMethod]
    public void GetCompletions_InfersMessageMembersForWaitForMessageVariablesAndHookParams()
    {
        const string code = """
            const reply = await client.waitForMessage("devices/+/reply", 5000);
            reply.jso
            """;

        var res = JavaScriptCompletionProvider.GetCompletions(
            code,
            code.Length,
            ScriptHookType.Workflow);

        Assert.IsTrue(res.HasItems);
        Assert.AreEqual("json", res.Items[0].Label);
        Assert.AreEqual("json()", res.Items[0].InsertText);
    }

    [TestMethod]
    public void GetCompletions_InsideSingleLineComment_SuppressesSuggestions()
    {
        const string code = "// client.";
        var res = JavaScriptCompletionProvider.GetCompletions(
            code,
            code.Length,
            ScriptHookType.Workflow,
            explicitTrigger: true);

        Assert.IsFalse(res.HasItems);
    }
}
