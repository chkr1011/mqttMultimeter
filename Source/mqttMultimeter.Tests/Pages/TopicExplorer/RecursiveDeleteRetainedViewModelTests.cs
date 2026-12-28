using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.TopicExplorer;
using mqttMultimeter.Tests.TestInfrastructure;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.TopicExplorer;

[TestClass]
public sealed class RecursiveDeleteRetainedViewModelTests
{
    static RetainedTopicCandidate CreateCandidate(TopicExplorerPageViewModel page, string topic, string payload, DateTime lastUpdated)
    {
        var node = new TopicExplorerTreeNodeViewModel(topic, null, page);
        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithRetainFlag(true)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();

        node.AddMessage(message);

        return new RetainedTopicCandidate(
            node,
            topic,
            payload,
            lastUpdated,
            "just now",
            MqttQualityOfServiceLevel.AtLeastOnce,
            message);
    }

    [TestMethod]
    public void AgeFilter_FiltersCandidatesByStaleness()
    {
        var mqtt = new FakeMqttClientService();
        var page = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);
        var now = DateTime.Now;

        var candidates = new[]
        {
            CreateCandidate(page, "a/fresh", "1", now.AddMinutes(-1)),
            CreateCandidate(page, "a/stale", "2", now.AddHours(-2)),
            CreateCandidate(page, "a/ancient", "3", now.AddDays(-10))
        };

        var dialog = new RecursiveDeleteRetainedViewModel("a/#", candidates, (_, _) => Task.CompletedTask, _ => { });

        Assert.AreEqual(3, dialog.AffectedCount);

        dialog.SelectedAgeFilterIndex = 2; // Older than 1 hour
        Assert.AreEqual(2, dialog.AffectedCount);

        dialog.SelectedAgeFilterIndex = 4; // Older than 7 days
        Assert.AreEqual(1, dialog.AffectedCount);
        Assert.AreEqual("a/ancient", dialog.FilteredCandidates[0].Topic);
    }

    [TestMethod]
    public async Task ExecuteDeleteAsync_DeletesAllAndClosesOnSuccess()
    {
        var mqtt = new FakeMqttClientService();
        var page = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);
        var now = DateTime.Now;
        var candidates = new[]
        {
            CreateCandidate(page, "home/t1", "1", now),
            CreateCandidate(page, "home/t2", "2", now)
        };

        var deletedTopics = new List<string>();
        var clearedNodes = 0;
        var closed = false;

        var dialog = new RecursiveDeleteRetainedViewModel(
            "home/#",
            candidates,
            (candidate, _) =>
            {
                deletedTopics.Add(candidate.Topic);
                return Task.CompletedTask;
            },
            node =>
            {
                node.MarkRetainedCleared();
                clearedNodes++;
            });

        dialog.CloseRequested += (_, _) => closed = true;

        await dialog.ExecuteDeleteAsync();

        CollectionAssert.AreEqual(new[] { "home/t1", "home/t2" }, deletedTopics);
        Assert.AreEqual(2, dialog.DeletedCount);
        Assert.AreEqual(0, dialog.FailedCount);
        Assert.AreEqual(2, clearedNodes);
        Assert.IsTrue(closed);
    }

    [TestMethod]
    public async Task ExecuteDeleteAsync_SupportsCancellationAndBackupExport()
    {
        var mqtt = new FakeMqttClientService();
        var page = new TopicExplorerPageViewModel(mqtt, NullLogger<TopicExplorerPageViewModel>.Instance);
        var now = DateTime.Now;
        var candidates = new[]
        {
            CreateCandidate(page, "branch/one", "1", now),
            CreateCandidate(page, "branch/two", "2", now),
            CreateCandidate(page, "branch/three", "3", now)
        };

        using var tempDir = new TemporaryDirectory();
        var backupFile = Path.Combine(tempDir.Path, "retained.mqtt_inflight");

        RecursiveDeleteRetainedViewModel? dialog = null;
        dialog = new RecursiveDeleteRetainedViewModel(
            "branch/#",
            candidates,
            async (_, token) =>
            {
                await Task.Yield();
                dialog!.Cancel(); // Cancel during first item
                token.ThrowIfCancellationRequested();
            },
            node => node.MarkRetainedCleared());

        await dialog.ExportBackupAsync(backupFile);
        Assert.IsTrue(File.Exists(backupFile));
        Assert.IsTrue(dialog.HasBackupStatus);

        await dialog.ExecuteDeleteAsync();

        Assert.IsFalse(dialog.IsDeleting);
        Assert.AreEqual(0, dialog.DeletedCount);
        Assert.IsTrue(dialog.ProgressText.Contains("Cancelled", StringComparison.Ordinal));
    }
}
