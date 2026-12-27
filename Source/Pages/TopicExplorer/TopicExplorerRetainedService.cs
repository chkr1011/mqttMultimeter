using mqttMultimeter.Services.Mqtt;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Pages.TopicExplorer;

internal sealed class TopicExplorerRetainedService(IMqttClientService mqttClientService)
{
    readonly IMqttClientService _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));

    public Task PublishEmptyRetainedAsync(string topic, MqttQualityOfServiceLevel qos, CancellationToken cancellationToken)
    {
        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithQualityOfServiceLevel(qos)
            .WithRetainFlag(true)
            .WithPayload(ArraySegment<byte>.Empty)
            .Build();

        return _mqttClientService.Publish(message, cancellationToken);
    }

    public RecursiveDeleteRetainedViewModel CreateRecursiveDeleteDialog(
        string branchDisplay,
        IReadOnlyList<RetainedTopicCandidate> candidates,
        Action<TopicExplorerTreeNodeViewModel> onNodeCleared)
    {
        return new RecursiveDeleteRetainedViewModel(
            branchDisplay,
            candidates,
            (candidate, token) => PublishEmptyRetainedAsync(candidate.Topic, candidate.QualityOfServiceLevel, token),
            onNodeCleared);
    }

    public static List<RetainedTopicCandidate> CollectRetainedCandidates(IEnumerable<TopicExplorerTreeNodeViewModel> roots)
    {
        var now = DateTime.Now;
        var results = new List<RetainedTopicCandidate>();

        void Walk(TopicExplorerTreeNodeViewModel node)
        {
            if (node.Item.IsRetained)
            {
                var updated = node.Item.LastUpdateTimestamp ?? now;
                results.Add(new RetainedTopicCandidate(
                    node,
                    node.FullPath,
                    node.Item.CurrentPayloadPreview ?? string.Empty,
                    updated,
                    RelativeAgeFormatter.Format(updated, now),
                    node.Item.LatestApplicationMessage?.QualityOfServiceLevel ?? MqttQualityOfServiceLevel.AtMostOnce,
                    node.Item.LatestApplicationMessage));
            }

            foreach (var child in node.NodesSource.Items)
            {
                Walk(child);
            }
        }

        foreach (var root in roots)
        {
            Walk(root);
        }

        results.Sort((a, b) => string.Compare(a.Topic, b.Topic, StringComparison.Ordinal));
        return results;
    }
}
