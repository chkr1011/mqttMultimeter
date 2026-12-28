using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Secrets;

namespace mqttMultimeter.Tests.Services.Secrets;

[TestClass]
public sealed class EnvironmentVariableResolverTests
{
    [TestMethod]
    public void Resolve_ReturnsEmptyForNullOrEmpty()
    {
        Assert.AreEqual(string.Empty, EnvironmentVariableResolver.Resolve(null));
        Assert.AreEqual(string.Empty, EnvironmentVariableResolver.Resolve(string.Empty));
    }

    [TestMethod]
    public void Resolve_ReturnsLiteralWhenNoReferencePresent()
    {
        var result = EnvironmentVariableResolver.Resolve("plain-p@ssw0rd!", _ => "unused");

        Assert.AreEqual("plain-p@ssw0rd!", result);
    }

    [TestMethod]
    public void Resolve_ReplacesSingleAndMultipleReferences()
    {
        var vars = new Dictionary<string, string>
        {
            ["MQTT_USER_SECRET"] = "s3cr3t",
            ["MQTT_SUFFIX"] = "2026"
        };

        var lookup = (string name) => vars.TryGetValue(name, out var val) ? val : null;

        Assert.AreEqual("s3cr3t", EnvironmentVariableResolver.Resolve("${MQTT_USER_SECRET}", lookup));
        Assert.AreEqual("pre-s3cr3t-2026", EnvironmentVariableResolver.Resolve("pre-${MQTT_USER_SECRET}-${MQTT_SUFFIX}", lookup));
    }

    [TestMethod]
    public void Resolve_ThrowsWhenReferencedVariableIsMissing()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => EnvironmentVariableResolver.Resolve("${MISSING_MQTT_SECRET}", _ => null));

        Assert.Contains("MISSING_MQTT_SECRET", exception.Message);
    }

    [TestMethod]
    public void ContainsReference_DetectsValidReferencesOnly()
    {
        Assert.IsTrue(EnvironmentVariableResolver.ContainsReference("${MQTT_PASSWORD}"));
        Assert.IsTrue(EnvironmentVariableResolver.ContainsReference("abc-${_TOKEN_1}"));
        Assert.IsFalse(EnvironmentVariableResolver.ContainsReference("plain-secret"));
        Assert.IsFalse(EnvironmentVariableResolver.ContainsReference("${123_INVALID}"));
        Assert.IsFalse(EnvironmentVariableResolver.ContainsReference("${UNCLOSED"));
        Assert.IsFalse(EnvironmentVariableResolver.ContainsReference(string.Empty));
    }
}
