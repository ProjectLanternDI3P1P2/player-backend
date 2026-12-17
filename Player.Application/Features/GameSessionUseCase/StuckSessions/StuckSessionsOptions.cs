namespace Player.Application.Features.GameSessionUseCase.StuckSessions;

public sealed class StuckSessionsOptions
{
    public const string SectionName = "StuckSessions";
    public int InactivityThresholdMinutes { get; init; } = 240;
    public int MetricRefreshSeconds { get; init; } = 60;
}
