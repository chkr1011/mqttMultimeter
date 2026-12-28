using System;
using System.Diagnostics;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Inflight;
using mqttMultimeter.Pages.Inflight.Filtering;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.Inflight;

[TestClass]
public sealed class InflightFilterMatcherTests
{
    static InflightPageItemViewModel CreateItem(
        string topic = "sensors/room1/temp",
        string payload = "22.5",
        MqttQualityOfServiceLevel qos = MqttQualityOfServiceLevel.AtMostOnce,
        bool retain = false,
        InflightMessageDirection direction = InflightMessageDirection.Received,
        DateTime? timestamp = null,
        bool pinned = false,
        params (string Key, string Value)[] userProperties)
    {
        var builder = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(Encoding.UTF8.GetBytes(payload))
            .WithQualityOfServiceLevel(qos)
            .WithRetainFlag(retain);

        foreach (var (key, value) in userProperties)
        {
            builder.WithUserProperty(key, Encoding.UTF8.GetBytes(value));
        }

        var item = InflightPageItemViewModelFactory.Create(
            builder.Build(),
            1,
            timestamp ?? new DateTime(2026, 6, 15, 12, 0, 0),
            direction);
        item.IsPinned = pinned;
        return item;
    }

    [TestMethod]
    public void TopicModes_MatchSubstringWildcardAndRegex()
    {
        var item = CreateItem("factory/zone2/sensor/temp");

        var substring = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            TopicQuery = "ZONE2/SENSOR",
            TopicMatchMode = InflightTopicMatchMode.Substring
        }, out var err1);
        Assert.IsNull(err1);
        Assert.IsTrue(substring.IsMatch(item));

        var wildcard = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            TopicQuery = "factory/+/sensor/#",
            TopicMatchMode = InflightTopicMatchMode.MqttWildcard
        }, out var err2);
        Assert.IsNull(err2);
        Assert.IsTrue(wildcard.IsMatch(item));
        Assert.IsFalse(wildcard.IsMatch(CreateItem("home/zone2/sensor/temp")));

        var regex = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            TopicQuery = @"^factory/zone\d+/sensor/(temp|hum)$",
            TopicMatchMode = InflightTopicMatchMode.Regex
        }, out var err3);
        Assert.IsNull(err3);
        Assert.IsTrue(regex.IsMatch(item));
        Assert.IsFalse(regex.IsMatch(CreateItem("factory/zone2/sensor/pressure")));
    }

    [TestMethod]
    public void InvalidRegex_ReportsValidationErrorWithoutThrowing()
    {
        var item = CreateItem("sensors/temp", "hello");

        var matcher = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            TopicQuery = "sensors/[unclosed",
            TopicMatchMode = InflightTopicMatchMode.Regex,
            PayloadQuery = "(invalid",
            PayloadUseRegex = true
        }, out var error);

        Assert.IsNotNull(error);
        StringAssert.Contains(error, "Topic regex");
        StringAssert.Contains(error, "Payload regex");
        // Does not throw and leaves item matching unaffected by broken regex terms.
        Assert.IsTrue(matcher.IsMatch(item));
    }

    [TestMethod]
    public void PayloadSearch_SupportsCaseSensitivityAndRegex()
    {
        var item = CreateItem(payload: """{"status":"OK","temp":42.7}""");

        var caseInsensitive = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            PayloadQuery = "ok",
            PayloadCaseSensitive = false
        }, out _);
        Assert.IsTrue(caseInsensitive.IsMatch(item));

        var caseSensitive = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            PayloadQuery = "ok",
            PayloadCaseSensitive = true
        }, out _);
        Assert.IsFalse(caseSensitive.IsMatch(item));

        var regex = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            PayloadQuery = @"""temp"":\d+\.\d+",
            PayloadUseRegex = true
        }, out var regexError);
        Assert.IsNull(regexError);
        Assert.IsTrue(regex.IsMatch(item));
    }

    [TestMethod]
    public void QosRetainDirectionAndPinnedFilters_WorkIndependentlyAndCombined()
    {
        var qos0 = CreateItem(qos: MqttQualityOfServiceLevel.AtMostOnce, retain: false, direction: InflightMessageDirection.Received);
        var qos1RetainedPub = CreateItem(qos: MqttQualityOfServiceLevel.AtLeastOnce, retain: true, direction: InflightMessageDirection.Published, pinned: true);
        var qos2 = CreateItem(qos: MqttQualityOfServiceLevel.ExactlyOnce, retain: false, direction: InflightMessageDirection.Received);

        var matcher = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            IncludeQos0 = false,
            IncludeQos1 = true,
            IncludeQos2 = false,
            RetainMode = InflightRetainFilterMode.RetainedOnly,
            DirectionMode = InflightDirectionFilterMode.PublishedOnly,
            PinnedOnly = true
        }, out _);

        Assert.IsFalse(matcher.IsMatch(qos0));
        Assert.IsTrue(matcher.IsMatch(qos1RetainedPub));
        Assert.IsFalse(matcher.IsMatch(qos2));

        var nonRetainedOnly = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            RetainMode = InflightRetainFilterMode.NonRetainedOnly
        }, out _);
        Assert.IsTrue(nonRetainedOnly.IsMatch(qos0));
        Assert.IsFalse(nonRetainedOnly.IsMatch(qos1RetainedPub));
    }

    [TestMethod]
    public void UserPropertyFilter_MatchesKeyAndValueOnSameProperty()
    {
        var item = CreateItem(userProperties: [("env", "production"), ("region", "eu-west")]);

        var bothOnSame = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            UserPropertyKey = "env",
            UserPropertyValue = "prod"
        }, out _);
        Assert.IsTrue(bothOnSame.IsMatch(item));

        var crossProperty = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            UserPropertyKey = "env",
            UserPropertyValue = "eu-west"
        }, out _);
        Assert.IsFalse(crossProperty.IsMatch(item));

        var keyOnly = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            UserPropertyKey = "region"
        }, out _);
        Assert.IsTrue(keyOnly.IsMatch(item));
    }

    [TestMethod]
    public void TimeRangeFilter_SupportsRelativeAndCustomBounds()
    {
        var now = new DateTime(2026, 6, 15, 12, 30, 0);
        var recent = CreateItem(timestamp: now.AddMinutes(-2));
        var old = CreateItem(timestamp: now.AddMinutes(-10));

        var last5Min = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            TimeRangeMode = InflightTimeRangeMode.Last5Minutes
        }, out var err1, now);
        Assert.IsNull(err1);
        Assert.IsTrue(last5Min.IsMatch(recent));
        Assert.IsFalse(last5Min.IsMatch(old));

        var custom = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            TimeRangeMode = InflightTimeRangeMode.Custom,
            CustomTimeFromText = "12:15:00",
            CustomTimeToText = "12:25:00"
        }, out var err2, now);
        Assert.IsNull(err2);
        Assert.IsFalse(custom.IsMatch(recent));
        Assert.IsTrue(custom.IsMatch(old));

        _ = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            TimeRangeMode = InflightTimeRangeMode.Custom,
            CustomTimeFromText = "not-a-time",
            CustomTimeToText = "12:00:00"
        }, out var err3, now);
        Assert.IsNotNull(err3);

        _ = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            TimeRangeMode = InflightTimeRangeMode.Custom,
            CustomTimeFromText = "13:00:00",
            CustomTimeToText = "12:00:00"
        }, out var err4, now);
        Assert.IsNotNull(err4);
    }

    [TestMethod]
    public void ExcludedTopics_ExcludeExactTopicsAndPrefixes()
    {
        Assert.AreEqual("sensors/room1/#", InflightFilterMatcher.BuildPrefixPattern("sensors/room1/temp"));
        Assert.AreEqual("sensors/#", InflightFilterMatcher.BuildPrefixPattern("sensors/temp"));
        Assert.AreEqual("heartbeat/#", InflightFilterMatcher.BuildPrefixPattern("heartbeat"));

        var broader = InflightFilterMatcher.BuildBroaderPrefixPatterns("factory/plant1/line2/sensor3/temp");
        CollectionAssert.AreEqual(
            new[] { "factory/plant1/line2/#", "factory/plant1/#", "factory/#" },
            new List<string>(broader));
        Assert.IsEmpty(InflightFilterMatcher.BuildBroaderPrefixPatterns("sensors/temp"));

        var matcher = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            ExcludedTopics = ["chatty/debug/#", "exact/noise"]
        }, out _);

        Assert.IsFalse(matcher.IsMatch(CreateItem("chatty/debug/a/b")));
        Assert.IsFalse(matcher.IsMatch(CreateItem("chatty/debug")));
        Assert.IsFalse(matcher.IsMatch(CreateItem("exact/noise")));
        Assert.IsTrue(matcher.IsMatch(CreateItem("exact/noise/child")));
        Assert.IsTrue(matcher.IsMatch(CreateItem("sensors/room1/temp")));
    }

    [TestMethod]
    public void MultiCriteriaFiltering_HandlesTenThousandMessagesEfficiently()
    {
        const int count = 10_000;
        var items = new InflightPageItemViewModel[count];
        var baseTime = new DateTime(2026, 6, 15, 12, 0, 0);

        for (var i = 0; i < count; i++)
        {
            var isTarget = i % 20 == 0;
            items[i] = CreateItem(
                topic: isTarget ? $"plant/line1/sensor/{i}" : $"plant/line2/noise/{i}",
                payload: isTarget ? $"{{\"alert\":\"HIGH\",\"id\":{i}}}" : $"{{\"ok\":{i}}}",
                qos: isTarget ? MqttQualityOfServiceLevel.AtLeastOnce : MqttQualityOfServiceLevel.AtMostOnce,
                timestamp: baseTime.AddMilliseconds(i),
                userProperties: isTarget ? [("severity", "high")] : [("severity", "info")]);
        }

        var matcher = InflightFilterMatcher.Create(new InflightFilterCriteria
        {
            TopicQuery = "plant/line1/sensor/+",
            TopicMatchMode = InflightTopicMatchMode.MqttWildcard,
            PayloadQuery = @"""alert"":""HIGH""",
            PayloadUseRegex = true,
            IncludeQos0 = false,
            IncludeQos1 = true,
            IncludeQos2 = false,
            UserPropertyKey = "severity",
            UserPropertyValue = "high",
            ExcludedTopics = ["plant/line2/#"]
        }, out var error, baseTime.AddMinutes(1));

        Assert.IsNull(error);

        var sw = Stopwatch.StartNew();
        var matches = 0;
        for (var i = 0; i < count; i++)
        {
            if (matcher.IsMatch(items[i]))
            {
                matches++;
            }
        }
        sw.Stop();

        Assert.AreEqual(500, matches);
        Assert.IsLessThan(2000, sw.ElapsedMilliseconds, $"Filtering 10,000 messages took {sw.ElapsedMilliseconds}ms.");
    }
}
