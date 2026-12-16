using FluentAssertions;
using Player.Domain.Enums;

namespace Player.Test.Domain.Enums;

public sealed class GameSessionStatusExtensionsTests
{
    private static readonly GameSessionStatus[] TerminalStatuses =
    [
        GameSessionStatus.Completed,
        GameSessionStatus.Defeated,
        GameSessionStatus.Abandoned,
        GameSessionStatus.Failed,
    ];

    private static readonly (GameSessionStatus Source, GameSessionStatus Target)[] AllowedPairs =
    [
        (GameSessionStatus.None, GameSessionStatus.Lobby),
        (GameSessionStatus.Lobby, GameSessionStatus.Pending),
        (GameSessionStatus.Lobby, GameSessionStatus.Active),
        (GameSessionStatus.Lobby, GameSessionStatus.Abandoned),
        (GameSessionStatus.Pending, GameSessionStatus.Active),
        (GameSessionStatus.Pending, GameSessionStatus.Abandoned),
        (GameSessionStatus.Pending, GameSessionStatus.Failed),
        (GameSessionStatus.Active, GameSessionStatus.Paused),
        (GameSessionStatus.Active, GameSessionStatus.Completed),
        (GameSessionStatus.Active, GameSessionStatus.Defeated),
        (GameSessionStatus.Active, GameSessionStatus.Abandoned),
        (GameSessionStatus.Active, GameSessionStatus.Failed),
        (GameSessionStatus.Paused, GameSessionStatus.Active),
        (GameSessionStatus.Paused, GameSessionStatus.Completed),
        (GameSessionStatus.Paused, GameSessionStatus.Defeated),
        (GameSessionStatus.Paused, GameSessionStatus.Abandoned),
        (GameSessionStatus.Paused, GameSessionStatus.Failed),
    ];

    public static TheoryData<GameSessionStatus, GameSessionStatus> AllowedTransitions
    {
        get
        {
            var data = new TheoryData<GameSessionStatus, GameSessionStatus>();
            foreach ((GameSessionStatus source, GameSessionStatus target) in AllowedPairs)
                data.Add(source, target);
            return data;
        }
    }

    [Fact]
    public void GameSessionStatus_ExposesTheExplicitCatalogue()
    {
        Enum.GetValues<GameSessionStatus>()
            .Select(status => status.ToString())
            .Should()
            .BeEquivalentTo(
                "None",
                "Lobby",
                "Pending",
                "Active",
                "Paused",
                "Completed",
                "Defeated",
                "Abandoned",
                "Failed"
            );
    }

    [Theory]
    [MemberData(nameof(AllowedTransitions))]
    public void CanTransitionTo_AnAllowedTransition_IsAccepted(
        GameSessionStatus source,
        GameSessionStatus target
    )
    {
        source.CanTransitionTo(target).Should().BeTrue();
    }

    [Fact]
    public void CanTransitionTo_EveryOtherTransition_IsRefused()
    {
        HashSet<(GameSessionStatus, GameSessionStatus)> allowed = AllowedPairs.ToHashSet();
        IEnumerable<(GameSessionStatus Source, GameSessionStatus Target)> everyPair =
            from source in Enum.GetValues<GameSessionStatus>()
            from target in Enum.GetValues<GameSessionStatus>()
            select (source, target);

        IEnumerable<(GameSessionStatus Source, GameSessionStatus Target)> refused = everyPair
            .Where(pair => !allowed.Contains(pair))
            .Where(pair => pair.Source.CanTransitionTo(pair.Target));

        refused.Should().BeEmpty();
    }

    [Fact]
    public void IsTerminal_IsTrueForExactlyTheFourEndStates()
    {
        Enum.GetValues<GameSessionStatus>()
            .Where(status => status.IsTerminal())
            .Should()
            .BeEquivalentTo(TerminalStatuses);
    }

    [Fact]
    public void IsRunning_IsTrueWhileTheRunIsPlayingOrSuspended()
    {
        Enum.GetValues<GameSessionStatus>()
            .Where(status => status.IsRunning())
            .Should()
            .BeEquivalentTo([GameSessionStatus.Active, GameSessionStatus.Paused]);
    }

    [Fact]
    public void OpenStatuses_AreTheStatusesThatStillHoldTheHeroes()
    {
        GameSessionStatusExtensions
            .OpenStatuses.Should()
            .BeEquivalentTo([
                GameSessionStatus.Lobby,
                GameSessionStatus.Pending,
                GameSessionStatus.Active,
                GameSessionStatus.Paused,
            ]);
    }
}
