using System.Diagnostics.Metrics;
using Player.Application.Abstractions;

namespace Player.Infrastructure.Observability;

/// <summary>US-PLAYER-18 instruments, exported by OpenTelemetry on the management port.</summary>
public sealed class StuckSessionMetrics : IStuckSessionMetrics
{
    public const string MeterName = "Player";
    public const string StuckSessionsInstrumentName = "player.sessions.stuck";
    public const string RepairedSessionsInstrumentName = "player.sessions.repaired";

    private readonly Counter<long> _repairedSessions;
    private long _stuckSessionCount;
    private int _hasStuckSessionCount;

    public StuckSessionMetrics(IMeterFactory meterFactory)
    {
        Meter meter = meterFactory.Create(MeterName);
        meter.CreateObservableGauge(
            StuckSessionsInstrumentName,
            ObserveStuckSessions,
            unit: "{session}",
            description: "Game sessions Pending or Active without activity beyond the configured threshold."
        );
        _repairedSessions = meter.CreateCounter<long>(
            RepairedSessionsInstrumentName,
            unit: "{session}",
            description: "Stuck game sessions repaired by an operator."
        );
    }

    public void RecordRepair() => _repairedSessions.Add(1);

    public void SetStuckSessionCount(long count)
    {
        Interlocked.Exchange(ref _stuckSessionCount, count);
        Interlocked.Exchange(ref _hasStuckSessionCount, 1);
    }

    // Nothing until the first successful count: a 0 would claim that no session is stuck.
    private IEnumerable<Measurement<long>> ObserveStuckSessions() =>
        Volatile.Read(ref _hasStuckSessionCount) == 0
            ? []
            : [new Measurement<long>(Interlocked.Read(ref _stuckSessionCount))];
}
