using Player.Application.Abstractions;

namespace Player.Application.Features.MatchmakingUseCase.FormMatchmakingGroups;

/// <summary>One pass of the matchmaker: expire stale searches, then group the players who wait.</summary>
public sealed record FormMatchmakingGroupsCommand : ICommand<IReadOnlyList<FormedMatch>>;
