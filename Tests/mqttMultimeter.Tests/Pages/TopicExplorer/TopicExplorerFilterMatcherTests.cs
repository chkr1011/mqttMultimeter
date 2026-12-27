using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.TopicExplorer;

namespace mqttMultimeter.Tests.Pages.TopicExplorer;

[TestClass]
public sealed class TopicExplorerFilterMatcherTests
{
    [TestMethod]
    public void TryCreate_EmptyOrWhitespace_ReturnsNullMatcherWithoutError()
    {
        var ok = TopicExplorerFilterMatcher.TryCreate("   ", TopicExplorerFilterMode.Substring, searchPayload: false, out var matcher, out var error);

        Assert.IsTrue(ok);
        Assert.IsNull(matcher);
        Assert.IsNull(error);
    }

    [TestMethod]
    public void SubstringMode_MatchesCaseInsensitively()
    {
        Assert.IsTrue(TopicExplorerFilterMatcher.TryCreate("LivingRoom", TopicExplorerFilterMode.Substring, searchPayload: false, out var matcher, out _));
        Assert.IsNotNull(matcher);

        Assert.IsTrue(matcher.IsMatch("home/livingroom/temperature", null));
        Assert.IsFalse(matcher.IsMatch("home/kitchen/temperature", null));
    }

    [TestMethod]
    public void MqttWildcardMode_SupportsSingleAndMultiLevelWildcards()
    {
        Assert.IsTrue(TopicExplorerFilterMatcher.TryCreate("home/+/temperature", TopicExplorerFilterMode.MqttWildcard, searchPayload: false, out var singleLevel, out _));
        Assert.IsNotNull(singleLevel);

        Assert.IsTrue(singleLevel.IsMatch("home/kitchen/temperature", null));
        Assert.IsFalse(singleLevel.IsMatch("home/kitchen/floor1/temperature", null));

        Assert.IsTrue(TopicExplorerFilterMatcher.TryCreate("sensors/#", TopicExplorerFilterMode.MqttWildcard, searchPayload: false, out var multiLevel, out _));
        Assert.IsNotNull(multiLevel);

        Assert.IsTrue(multiLevel.IsMatch("sensors/rack1/cpu/temp", null));
        Assert.IsFalse(multiLevel.IsMatch("home/sensors/temp", null));
    }

    [TestMethod]
    public void RegexMode_MatchesValidPatternAndRejectsInvalidPattern()
    {
        Assert.IsTrue(TopicExplorerFilterMatcher.TryCreate(@"^device/\d+/status$", TopicExplorerFilterMode.Regex, searchPayload: false, out var matcher, out var error));
        Assert.IsNotNull(matcher);
        Assert.IsNull(error);

        Assert.IsTrue(matcher.IsMatch("device/42/status", null));
        Assert.IsFalse(matcher.IsMatch("device/abc/status", null));

        var invalidOk = TopicExplorerFilterMatcher.TryCreate("[unclosed", TopicExplorerFilterMode.Regex, searchPayload: false, out var invalidMatcher, out var invalidError);
        Assert.IsFalse(invalidOk);
        Assert.IsNull(invalidMatcher);
        Assert.IsFalse(string.IsNullOrEmpty(invalidError));
    }

    [TestMethod]
    public void SearchPayload_MatchesLatestPayloadOnlyWhenEnabled()
    {
        Assert.IsTrue(TopicExplorerFilterMatcher.TryCreate("critical", TopicExplorerFilterMode.Substring, searchPayload: false, out var topicOnly, out _));
        Assert.IsTrue(TopicExplorerFilterMatcher.TryCreate("critical", TopicExplorerFilterMode.Substring, searchPayload: true, out var withPayload, out _));

        Assert.IsFalse(topicOnly!.IsMatch("alerts/node1", "{\"level\":\"CRITICAL\"}"));
        Assert.IsTrue(withPayload!.IsMatch("alerts/node1", "{\"level\":\"CRITICAL\"}"));
    }
}
