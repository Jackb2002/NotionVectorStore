using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NotionVectorStore.Core.Interfaces;
using NotionVectorStore.Core.Pipeline;
using NotionVectorStore.Ingest;

namespace NotionVectorStore.Ingest.Tests;

public class WorkerTests
{
    [Fact]
    public async Task ExecuteAsync_CallsPipeline_ThenStopsApplication()
    {
        var pipeline = Substitute.For<IngestPipelineBase>();
        var notionClient = Substitute.For<INotionClient>();
        var lifetime = Substitute.For<IHostApplicationLifetime>();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["NOTION_DATABASE_IDS"] = "db-a,db-b"
            })
            .Build();

        var worker = new Worker(pipeline, notionClient, config, new NullLogger<Worker>(), lifetime);
        await worker.StartAsync(CancellationToken.None);
        // Wait for ExecuteAsync to complete before asserting — BackgroundService runs on a background thread
        await (worker.ExecuteTask ?? Task.CompletedTask);
        await worker.StopAsync(CancellationToken.None);

        await pipeline.Received(1).RunAsync(
            Arg.Is<IEnumerable<string>>(ids => ids.SequenceEqual(new[] { "db-a", "db-b" })),
            Arg.Is<IEnumerable<string>>(ids => !ids.Any()),
            Arg.Any<CancellationToken>());
        lifetime.Received(1).StopApplication();
    }

    [Fact]
    public async Task ExecuteAsync_ExpandsRootPageIds_ViaPageTree()
    {
        var pipeline = Substitute.For<IngestPipelineBase>();
        var notionClient = Substitute.For<INotionClient>();
        var lifetime = Substitute.For<IHostApplicationLifetime>();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["NOTION_PAGE_IDS"] = "root-1"
            })
            .Build();
        notionClient.GetPageTreeAsync("root-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Core.Models.PageTreeNode>>(
            [
                new Core.Models.PageTreeNode("root-1", "Root", null, true),
                new Core.Models.PageTreeNode("child-1", "Child", "root-1", true)
            ]));

        var worker = new Worker(pipeline, notionClient, config, new NullLogger<Worker>(), lifetime);
        await worker.StartAsync(CancellationToken.None);
        await (worker.ExecuteTask ?? Task.CompletedTask);
        await worker.StopAsync(CancellationToken.None);

        await pipeline.Received(1).RunAsync(
            Arg.Any<IEnumerable<string>>(),
            Arg.Is<IEnumerable<string>>(ids => ids.SequenceEqual(new[] { "root-1", "child-1" })),
            Arg.Any<CancellationToken>());
    }
}
