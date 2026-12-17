namespace Player.Application.Abstractions;

/// <summary>US-PLAYER-18 metrics: stuck game sessions and operator repairs.</summary>
public interface IStuckSessionMetrics
{
    /// <summary>Counts one committed operator repair.</summary>
    void RecordRepair();

    /// <summary>Publishes the latest number of stuck sessions read from the database.</summary>
    void SetStuckSessionCount(long count);
}
