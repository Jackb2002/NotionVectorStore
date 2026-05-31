using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NotionVectorStore.Core.Pipeline;
using NotionVectorStore.Ingest;

namespace NotionVectorStore.Ingest.Tests;

public class WorkerTests
{
    [Fact]
    public async Task ExecuteAsync_CallsPipeline_ThenStopsApplication()
    {
        var pipeline = Substitute.For<IngestPipelineBase>();
        var lifetime = Substitute.For<IHostApplicationLifetime>();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["NOTION_DATABASE_IDS"] = "db-a,db-b"
            })
            .Build();

        var worker = new Worker(pipeline, config, new NullLogger<Worker>(), lifetime);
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
}
