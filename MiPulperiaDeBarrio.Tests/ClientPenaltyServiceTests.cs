using Microsoft.Extensions.Configuration;
using MiPulperiaDeBarrio.Services;

namespace MiPulperiaDeBarrio.Tests;

public sealed class ClientPenaltyServiceTests
{
    [Fact]
    public void ThirdCancellationBansClientTemporarily()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ClientPenalty:CancellationsBeforeBan"] = "3",
                ["ClientPenalty:BanMinutes"] = "30"
            })
            .Build();
        var penalties = new ClientPenaltyService(configuration, TimeProvider.System);

        penalties.RecordCancellation(10);
        penalties.RecordCancellation(10);
        Assert.False(penalties.IsBanned(10));

        penalties.RecordCancellation(10);
        Assert.True(penalties.IsBanned(10));
    }

    [Fact]
    public void CancellationCountsAreIndependentPerClient()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ClientPenalty:CancellationsBeforeBan"] = "2"
            })
            .Build();
        var penalties = new ClientPenaltyService(configuration, TimeProvider.System);

        penalties.RecordCancellation(10);
        penalties.RecordCancellation(20);

        Assert.False(penalties.IsBanned(10));
        Assert.False(penalties.IsBanned(20));

        penalties.RecordCancellation(10);

        Assert.True(penalties.IsBanned(10));
        Assert.False(penalties.IsBanned(20));
    }

    [Fact]
    public void BanExpiresAndStartsFreshCancellationCount()
    {
        var timeProvider = new TestTimeProvider();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ClientPenalty:CancellationsBeforeBan"] = "1",
                ["ClientPenalty:BanMinutes"] = "5"
            })
            .Build();
        var penalties = new ClientPenaltyService(configuration, timeProvider);

        penalties.RecordCancellation(30);
        Assert.True(penalties.IsBanned(30));

        timeProvider.Advance(TimeSpan.FromMinutes(5));

        Assert.False(penalties.IsBanned(30));
        penalties.RecordCancellation(30);
        Assert.True(penalties.IsBanned(30));
    }

    private sealed class TestTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now = _now.Add(duration);
    }
}
