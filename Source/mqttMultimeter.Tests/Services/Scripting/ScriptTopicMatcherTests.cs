using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Scripting;

namespace mqttMultimeter.Tests.Services.Scripting;

[TestClass]
public sealed class ScriptTopicMatcherTests
{
    [TestMethod]
    public void IsMatch_EmptyOrRootWildcardMatchesAnyTopic()
    {
        Assert.IsTrue(ScriptTopicMatcher.IsMatch("sensors/kitchen/temp", ""));
        Assert.IsTrue(ScriptTopicMatcher.IsMatch("sensors/kitchen/temp", "   "));
        Assert.IsTrue(ScriptTopicMatcher.IsMatch("sensors/kitchen/temp", "#"));
    }

    [TestMethod]
    public void IsMatch_SupportsSingleAndMultiLevelMqttWildcards()
    {
        Assert.IsTrue(ScriptTopicMatcher.IsMatch("sensors/kitchen/temp", "sensors/+/temp"));
        Assert.IsFalse(ScriptTopicMatcher.IsMatch("sensors/kitchen/humidity", "sensors/+/temp"));
        Assert.IsTrue(ScriptTopicMatcher.IsMatch("sensors/floor1/kitchen/temp", "sensors/#"));
        Assert.IsFalse(ScriptTopicMatcher.IsMatch("devices/floor1/kitchen/temp", "sensors/#"));
    }

    [TestMethod]
    public void IsMatch_InvalidFilterReturnsFalseWithoutThrowing()
    {
        Assert.IsFalse(ScriptTopicMatcher.IsMatch("sensors/temp", "sensors/#/invalid"));
        Assert.IsFalse(ScriptTopicMatcher.IsMatch("", "sensors/+"));
    }
}
