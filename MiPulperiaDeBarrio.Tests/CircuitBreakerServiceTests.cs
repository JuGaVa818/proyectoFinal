using Microsoft.Extensions.Configuration;
using MiPulperiaDeBarrio.Services;
using Polly.CircuitBreaker;

namespace MiPulperiaDeBarrio.Tests;

public sealed class CircuitBreakerServiceTests
{
    [Fact]
    public async Task FailureOpensCircuitAndSuccessClosesIt()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CircuitBreaker:OpenSeconds"] = "60"
            })
            .Build();
        var publisher = new TestPublisher();
        var circuit = new CircuitBreakerService(configuration, publisher);

        await circuit.RecordFailureAsync(7);
        Assert.True(circuit.IsOpen(7));

        await circuit.RecordSuccessAsync(7);
        Assert.False(circuit.IsOpen(7));
        Assert.Collection(
            publisher.Events,
            item => Assert.Equal((7, true), item),
            item => Assert.Equal((7, false), item));
    }

    [Fact]
    public async Task DifferentBranchesHaveIndependentCircuits()
    {
        var configuration = new ConfigurationBuilder().Build();
        var circuit = new CircuitBreakerService(configuration, new TestPublisher());

        await circuit.RecordFailureAsync(1);

        Assert.True(circuit.IsOpen(1));
        Assert.False(circuit.IsOpen(2));
    }

    [Fact]
    public async Task PollyOpensAfterConfiguredFailureThresholdAndRejectsCalls()
    {
        var publisher = new TestPublisher();
        var circuit = new CircuitBreakerService(Configuration(
            ("CircuitBreaker:FailureThreshold", "2"),
            ("CircuitBreaker:OpenSeconds", "60")), publisher);
        Func<CancellationToken, Task<int>> fail =
            _ => Task.FromException<int>(new InvalidOperationException("database unavailable"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => circuit.ExecuteAsync(4, fail, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => circuit.ExecuteAsync(4, fail, CancellationToken.None));

        Assert.True(circuit.IsOpen(4));
        await Assert.ThrowsAsync<BrokenCircuitException>(
            () => circuit.ExecuteAsync(4, fail, CancellationToken.None));
    }

    [Fact]
    public async Task CancellationDoesNotCountAsCircuitFailure()
    {
        var circuit = new CircuitBreakerService(Configuration(
            ("CircuitBreaker:FailureThreshold", "1")), new TestPublisher());

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            circuit.ExecuteAsync<int>(
                5,
                _ => Task.FromException<int>(new OperationCanceledException()),
                CancellationToken.None));

        Assert.False(circuit.IsOpen(5));
    }

    private static IConfiguration Configuration(params (string Key, string Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(item => item.Key, item => (string?)item.Value))
            .Build();

    private sealed class TestPublisher : ICircuitStatusPublisher
    {
        public List<(int SucursalId, bool IsOpen)> Events { get; } = [];

        public Task PublishAsync(int sucursalId, bool isOpen)
        {
            Events.Add((sucursalId, isOpen));
            return Task.CompletedTask;
        }
    }
}
