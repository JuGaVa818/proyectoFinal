using System.Collections.Concurrent;
using Polly;
using Polly.CircuitBreaker;

namespace MiPulperiaDeBarrio.Services;

public sealed class CircuitBreakerService
{
    private readonly ConcurrentDictionary<int, AsyncCircuitBreakerPolicy> _states = new();
    private readonly TimeSpan _openDuration;
    private readonly int _failureThreshold;
    private readonly ICircuitStatusPublisher _publisher;
    private readonly ConcurrentDictionary<int, CancellationTokenSource> _closeSchedules = new();

    public CircuitBreakerService(IConfiguration configuration, ICircuitStatusPublisher publisher)
    {
        var seconds = configuration.GetValue("CircuitBreaker:OpenSeconds", 60);
        _openDuration = TimeSpan.FromSeconds(Math.Max(seconds, 1));
        _failureThreshold = configuration.GetValue("CircuitBreaker:FailureThreshold", 3);
        _publisher = publisher;
    }

    public bool IsOpen(int sucursalId) =>
        _states.GetOrAdd(sucursalId, CreatePolicy).CircuitState is CircuitState.Open or CircuitState.Isolated;

    public async Task RecordFailureAsync(int sucursalId)
    {
        var policy = _states.GetOrAdd(sucursalId, CreatePolicy);
        policy.Isolate();
        ScheduleClose(sucursalId, policy);
        await PublishAsync(sucursalId, true);
    }

    public async Task RecordSuccessAsync(int sucursalId)
    {
        _states.GetOrAdd(sucursalId, CreatePolicy).Reset();
        await PublishAsync(sucursalId, false);
    }

    public Task PublishCurrentStatusAsync(int sucursalId)
    {
        var isOpen = IsOpen(sucursalId);
        if (isOpen)
        {
            ScheduleClose(sucursalId, _states.GetOrAdd(sucursalId, CreatePolicy));
        }
        return PublishAsync(sucursalId, isOpen);
    }

    public Task<T> ExecuteAsync<T>(
        int sucursalId,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        var policy = _states.GetOrAdd(sucursalId, CreatePolicy);
        return policy.ExecuteAsync(operation, cancellationToken);
    }

    public Task ExecuteAsync(
        int sucursalId,
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken)
    {
        var policy = _states.GetOrAdd(sucursalId, CreatePolicy);
        return policy.ExecuteAsync(operation, cancellationToken);
    }

    private AsyncCircuitBreakerPolicy CreatePolicy(int sucursalId) =>
        Policy.Handle<Exception>(exception => exception is not OperationCanceledException)
            .CircuitBreakerAsync(
                exceptionsAllowedBeforeBreaking: Math.Max(_failureThreshold, 1),
                durationOfBreak: _openDuration);

    private void ScheduleClose(int sucursalId, AsyncCircuitBreakerPolicy policy)
    {
        var cancellation = new CancellationTokenSource();
        if (_closeSchedules.AddOrUpdate(
                sucursalId,
                cancellation,
                (_, previous) =>
                {
                    previous.Cancel();
                    return cancellation;
                }) == cancellation)
        {
            _ = CloseAfterDurationAsync(sucursalId, policy, cancellation);
        }
    }

    private async Task CloseAfterDurationAsync(
        int sucursalId,
        AsyncCircuitBreakerPolicy policy,
        CancellationTokenSource cancellation)
    {
        try
        {
            await Task.Delay(_openDuration, cancellation.Token);
            if (_closeSchedules.TryGetValue(sucursalId, out var currentSchedule) &&
                ReferenceEquals(currentSchedule, cancellation) &&
                _states.TryGetValue(sucursalId, out var currentPolicy) &&
                ReferenceEquals(currentPolicy, policy))
            {
                _closeSchedules.TryRemove(sucursalId, out _);
                policy.Reset();
                await PublishAsync(sucursalId, false);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            cancellation.Dispose();
        }
    }

    private Task PublishAsync(int sucursalId, bool isOpen) =>
        _publisher.PublishAsync(sucursalId, isOpen);
}
