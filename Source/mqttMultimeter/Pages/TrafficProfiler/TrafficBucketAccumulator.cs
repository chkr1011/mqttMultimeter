using mqttMultimeter.Controls.Charts;
using mqttMultimeter.Pages.BrokerDashboard;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Pages.TrafficProfiler;

internal readonly record struct TrafficBucketSnapshot(
    long Messages,
    long Bytes,
    long OutboundMessages,
    long OutboundBytes,
    long Qos0,
    long Qos1,
    long Qos2,
    long Retained,
    long NonRetained,
    long Dup,
    long LargePayloads,
    long TopicSmells,
    Dictionary<string, (long Messages, long Bytes)>? TopicStats,
    bool TopicLimitHit);

internal sealed class TrafficBucketAccumulator(int maxTrackedTopics, int largePayloadThresholdBytes)
{
    readonly Lock _gate = new();
    readonly Dictionary<string, (long Messages, long Bytes)> _pendingByTopic = new(StringComparer.Ordinal);
    readonly TimeSeriesRingBuffer _payloadSizesBuffer = new(500);

    int _maxTrackedTopics = Math.Max(1, maxTrackedTopics);
    bool _bucketTopicLimitHit;

    long _bucketMessages;
    long _bucketBytes;
    long _bucketOutboundMessages;
    long _bucketOutboundBytes;
    long _bucketQos0;
    long _bucketQos1;
    long _bucketQos2;
    long _bucketRetained;
    long _bucketNonRetained;
    long _bucketDup;
    long _bucketLargePayloads;
    long _bucketTopicSmells;

    public TimeSeriesSnapshot GetPayloadSizesSnapshot() => _payloadSizesBuffer.GetSnapshot();

    public void SetMaxTrackedTopics(int maxTrackedTopics)
    {
        lock (_gate)
        {
            _maxTrackedTopics = Math.Max(1, maxTrackedTopics);
        }
    }

    public void Record(MqttApplicationMessage message, bool includeSysTopics)
    {
        var topic = message.Topic ?? string.Empty;
        if (!includeSysTopics && SysMetricParser.IsSysTopic(topic))
        {
            return;
        }

        var payloadBytes = (int)message.Payload.Length;
        _payloadSizesBuffer.Add(payloadBytes);

        lock (_gate)
        {
            _bucketMessages++;
            _bucketBytes += payloadBytes;

            switch (message.QualityOfServiceLevel)
            {
                case MqttQualityOfServiceLevel.AtMostOnce:
                    _bucketQos0++;
                    break;
                case MqttQualityOfServiceLevel.AtLeastOnce:
                    _bucketQos1++;
                    break;
                case MqttQualityOfServiceLevel.ExactlyOnce:
                    _bucketQos2++;
                    break;
            }

            if (message.Retain)
            {
                _bucketRetained++;
            }
            else
            {
                _bucketNonRetained++;
            }

            if (message.Dup)
            {
                _bucketDup++;
            }

            if (payloadBytes > largePayloadThresholdBytes)
            {
                _bucketLargePayloads++;
            }

            if (TrafficProfilerTopicViewModel.DetectTopicSmell(topic))
            {
                _bucketTopicSmells++;
            }

            if (_pendingByTopic.TryGetValue(topic, out var current))
            {
                _pendingByTopic[topic] = (current.Messages + 1, current.Bytes + payloadBytes);
            }
            else
            {
                var pendingCapacity = Math.Max(_maxTrackedTopics * 2, 4_000);
                if (_pendingByTopic.Count >= pendingCapacity)
                {
                    CompactPendingTopicsUnsafe();
                    _bucketTopicLimitHit = true;
                }

                _pendingByTopic[topic] = (1, payloadBytes);
            }
        }
    }

    public void RecordOutbound(MqttApplicationMessage message, bool includeSysTopics)
    {
        var topic = message.Topic ?? string.Empty;
        if (!includeSysTopics && SysMetricParser.IsSysTopic(topic))
        {
            return;
        }

        var payloadBytes = (int)message.Payload.Length;

        lock (_gate)
        {
            _bucketOutboundMessages++;
            _bucketOutboundBytes += payloadBytes;
        }
    }

    public TrafficBucketSnapshot Drain()
    {
        lock (_gate)
        {
            Dictionary<string, (long Messages, long Bytes)>? topicSnapshot = null;
            if (_pendingByTopic.Count > 0)
            {
                topicSnapshot = new Dictionary<string, (long Messages, long Bytes)>(_pendingByTopic, StringComparer.Ordinal);
                _pendingByTopic.Clear();
            }

            var snapshot = new TrafficBucketSnapshot(
                _bucketMessages,
                _bucketBytes,
                _bucketOutboundMessages,
                _bucketOutboundBytes,
                _bucketQos0,
                _bucketQos1,
                _bucketQos2,
                _bucketRetained,
                _bucketNonRetained,
                _bucketDup,
                _bucketLargePayloads,
                _bucketTopicSmells,
                topicSnapshot,
                _bucketTopicLimitHit);

            ResetCountersUnsafe();
            return snapshot;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _pendingByTopic.Clear();
            ResetCountersUnsafe();
        }

        _payloadSizesBuffer.Clear();
    }

    void ResetCountersUnsafe()
    {
        _bucketMessages = 0;
        _bucketBytes = 0;
        _bucketOutboundMessages = 0;
        _bucketOutboundBytes = 0;
        _bucketQos0 = 0;
        _bucketQos1 = 0;
        _bucketQos2 = 0;
        _bucketRetained = 0;
        _bucketNonRetained = 0;
        _bucketDup = 0;
        _bucketLargePayloads = 0;
        _bucketTopicSmells = 0;
        _bucketTopicLimitHit = false;
    }

    void CompactPendingTopicsUnsafe()
    {
        var keepCount = Math.Max(1, _maxTrackedTopics);
        var topEntries = _pendingByTopic
            .OrderByDescending(kvp => kvp.Value.Messages)
            .ThenByDescending(kvp => kvp.Value.Bytes)
            .Take(keepCount)
            .ToList();

        _pendingByTopic.Clear();
        foreach (var (key, value) in topEntries)
        {
            _pendingByTopic[key] = value;
        }
    }
}
