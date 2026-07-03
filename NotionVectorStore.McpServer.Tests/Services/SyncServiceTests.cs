using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NotionVectorStore.Core.Pipeline;
using NotionVectorStore.McpServer.Services;
using NSubstitute;

namespace NotionVectorStore.McpServer.Tests.Services;

public class SyncServiceTests
{
    private static (SyncService svc, IngestPipelineBase pipeline, ISettingsService settings) BuildSut()
    {
        var pipeline = Substitute.For<IngestPipelineBase>();
        var settings = Substitute.For<ISettingsService>();
        settings.GetSettings().Returns(new WikiSettings(
            NotionDatabaseIds: [],
            ChunkSize: 200,
            ChunkOverlap: 20,
            TopK: 5,
            SyncSchedule: "02:00"));

        var pageTree = Substitute.For<IPageTreeService>();
        pageTree.GetCheckedPageIds().Returns(["page-1"]);

        var services = new ServiceCollection()
            .AddTransient(_ => pipeline)
            .BuildServiceProvider();

        var svc = new SyncService(services, settings, pageTree, new NullLogger<SyncService>());
        return (svc, pipeline, settings);
    }

    [Fact]
    public async Task TriggerAsync_RunsPipeline_WithSettingsPageIds()
    {
        var (svc, pipeline, _) = BuildSut();

        await svc.TriggerAsync();

        await pipeline.Received(1).RunAsync(
            Arg.Is<IEnumerable<string>>(ids => !ids.Any()),
            Arg.Is<IEnumerable<string>>(ids => ids.SequenceEqual(new[] { "page-1" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TriggerAsync_SetsIsRunning_ThenClearsIt()
    {
        var (svc, pipeline, _) = BuildSut();
        var runningDuring = false;
        pipeline.RunAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                runningDuring = svc.IsRunning;
                return Task.CompletedTask;
            });

        await svc.TriggerAsync();

        runningDuring.Should().BeTrue();
        svc.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task TriggerAsync_SetsLastSyncTime_OnSuccess()
    {
        var (svc, _, _) = BuildSut();
        var before = DateTimeOffset.UtcNow;

        await svc.TriggerAsync();

        svc.LastSyncTime.Should().NotBeNull();
        svc.LastSyncTime!.Value.Should().BeOnOrAfter(before);
    }

    [Fact]
    public async Task TriggerAsync_SetsLastSyncError_OnFailure()
    {
        var (svc, pipeline, _) = BuildSut();
        pipeline.RunAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("Notion unreachable")));

        await svc.TriggerAsync();

        svc.LastSyncError.Should().Contain("Notion unreachable");
        svc.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task TriggerAsync_FiresStateChanged_OnCompletion()
    {
        var (svc, _, _) = BuildSut();
        var fired = 0;
        svc.StateChanged += () => fired++;

        await svc.TriggerAsync();

        fired.Should().Be(2); // fires once at start, once at end
    }

    [Fact]
    public void NextSyncTime_ReturnsDateBasedOnSchedule()
    {
        var (svc, _, _) = BuildSut();

        svc.NextSyncTime.Should().NotBeNull();
        var next = svc.NextSyncTime!.Value;
        next.LocalDateTime.Hour.Should().Be(2);
        next.LocalDateTime.Minute.Should().Be(0);
        next.Should().BeAfter(DateTimeOffset.Now.AddSeconds(-1));
    }
}
