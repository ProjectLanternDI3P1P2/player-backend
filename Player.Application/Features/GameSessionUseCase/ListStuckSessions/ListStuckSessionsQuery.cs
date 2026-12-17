using MediatR;

namespace Player.Application.Features.GameSessionUseCase.ListStuckSessions;

public sealed record ListStuckSessionsQuery : IRequest<StuckSessionReport>;
