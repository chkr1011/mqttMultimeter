using System.Text;
using mqttMultimeter.Controls;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Services.Secrets;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Mqtt;

internal static class MqttMessageMapper
{
    public static async Task<MqttApplicationMessage> BuildPublishMessageAsync(
        PublishItemViewModel item,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        var payload = await BufferPayloadReader.ReadBytesAsync(item.Payload, item.PayloadFormat, cancellationToken)
            .ConfigureAwait(false);

        var builder = new MqttApplicationMessageBuilder()
            .WithTopic(item.Topic)
            .WithQualityOfServiceLevel(item.QualityOfServiceLevel.Value)
            .WithRetainFlag(item.Retain)
            .WithMessageExpiryInterval(item.MessageExpiryInterval)
            .WithContentType(item.ContentType)
            .WithPayloadFormatIndicator(item.PayloadFormatIndicator.Value)
            .WithPayload(payload)
            .WithResponseTopic(item.ResponseTopic);

        if (item.SubscriptionIdentifier > 0)
        {
            builder.WithSubscriptionIdentifier(item.SubscriptionIdentifier);
        }

        if (item.TopicAlias > 0)
        {
            builder.WithTopicAlias(item.TopicAlias);
        }

        foreach (var userProperty in item.UserProperties.Items)
        {
            if (!string.IsNullOrEmpty(userProperty.Name))
            {
                var resolvedValue = EnvironmentVariableResolver.Resolve(userProperty.Value);
                builder.WithUserProperty(userProperty.Name, Encoding.UTF8.GetBytes(resolvedValue));
            }
        }

        return builder.Build();
    }

    public static MqttClientSubscribeOptions BuildSubscribeOptions(SubscriptionItemViewModel subscriptionItem)
    {
        ArgumentNullException.ThrowIfNull(subscriptionItem);

        var topicFilter = new MqttTopicFilterBuilder()
            .WithTopic(subscriptionItem.Topic)
            .WithQualityOfServiceLevel(subscriptionItem.QualityOfServiceLevel.Value)
            .WithNoLocal(subscriptionItem.NoLocal)
            .WithRetainHandling(subscriptionItem.RetainHandling.Value)
            .WithRetainAsPublished(subscriptionItem.RetainAsPublished)
            .Build();

        var builder = new MqttClientSubscribeOptionsBuilder().WithTopicFilter(topicFilter);

        foreach (var userProperty in subscriptionItem.UserProperties.Items)
        {
            if (!string.IsNullOrEmpty(userProperty.Name))
            {
                var resolvedValue = EnvironmentVariableResolver.Resolve(userProperty.Value);
                builder.WithUserProperty(userProperty.Name, Encoding.UTF8.GetBytes(resolvedValue));
            }
        }

        return builder.Build();
    }

    public static MqttClientSubscribeOptions BuildSubscribeOptions(
        string topicFilter,
        MqttQualityOfServiceLevel qualityOfServiceLevel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topicFilter);

        var filter = new MqttTopicFilterBuilder()
            .WithTopic(topicFilter)
            .WithQualityOfServiceLevel(qualityOfServiceLevel)
            .Build();

        return new MqttClientSubscribeOptionsBuilder()
            .WithTopicFilter(filter)
            .Build();
    }
}
