using System.Collections.Concurrent;

namespace MiPulperiaDeBarrio.Services;

public sealed class ClientPenaltyService
{
    private readonly ConcurrentDictionary<int, PenaltyState> _states = new();
    private readonly int _cancellationsBeforeBan;
    private readonly TimeSpan _banDuration;
    private readonly TimeProvider _timeProvider;

    public ClientPenaltyService(IConfiguration configuration, TimeProvider timeProvider)
    {
        _cancellationsBeforeBan = configuration.GetValue("ClientPenalty:CancellationsBeforeBan", 3);
        _banDuration = TimeSpan.FromMinutes(configuration.GetValue("ClientPenalty:BanMinutes", 30));
        _timeProvider = timeProvider;
    }

    public bool IsBanned(int clientId)
    {
        var state = _states.GetOrAdd(clientId, _ => new PenaltyState());
        if (state.BannedUntil is { } until && _timeProvider.GetUtcNow() >= until)
        {
            state.BannedUntil = null;
            state.Cancellations = 0;
        }
        return state.BannedUntil is not null;
    }

    public void RecordCancellation(int clientId)
    {
        var state = _states.GetOrAdd(clientId, _ => new PenaltyState());
        state.Cancellations++;
        if (state.Cancellations >= _cancellationsBeforeBan)
        {
            state.BannedUntil = _timeProvider.GetUtcNow().Add(_banDuration);
        }
    }

    private sealed class PenaltyState
    {
        public int Cancellations;
        public DateTimeOffset? BannedUntil;
    }
}
