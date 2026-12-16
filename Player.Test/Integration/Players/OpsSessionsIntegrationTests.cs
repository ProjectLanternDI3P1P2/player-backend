using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Infrastructure.Persistence;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Test.Integration.Players;

[Collection(PlayerEndpointCollection.Name)]
public sealed class OpsSessionsIntegrationTests(PlayerEndpointFixture fixture)
{
    private const string OpsRoles = """{"roles":["default-roles-lantern","player-ops"]}""";
    private const string StuckListUrl = "/api/player/v1/ops/stuck-sessions";

    [Fact]
    public async Task ListStuckSessions_WithoutUserId_Returns401()
    {
        HttpClient client = Client(userId: null, roles: OpsRoles);

        HttpResponseMessage response = await client.GetAsync(
            StuckListUrl,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ListStuckSessions_PlayerWithoutRoles_Returns403()
    {
        HttpClient client = Client(Guid.NewGuid().ToString(), roles: null);

        HttpResponseMessage response = await client.GetAsync(
            StuckListUrl,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ListStuckSessions_WithAGenericPlayerRole_Returns403()
    {
        HttpClient client = Client(
            Guid.NewGuid().ToString(),
            """{"roles":["default-roles-lantern","player"]}"""
        );

        HttpResponseMessage response = await client.GetAsync(
            StuckListUrl,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ListStuckSessions_AsOperator_ListsOnlyStuckSessionsAndCreatesNoPlayer()
    {
        string operatorId = Guid.NewGuid().ToString();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        (Guid playerId, Guid[] heroIds) = await SeedPlayerWithHeroesAsync(3);
        Guid stuckSessionId = Guid.NewGuid();
        Guid freshSessionId = Guid.NewGuid();
        Guid lobbySessionId = Guid.NewGuid();
        await fixture.SeedAsync(async context =>
        {
            context.Add(
                Session(
                    stuckSessionId,
                    playerId,
                    heroIds[0],
                    GameSessionStatus.Active,
                    now.AddHours(-5)
                )
            );
            context.Add(
                Session(freshSessionId, playerId, heroIds[1], GameSessionStatus.Active, now)
            );
            context.Add(
                Session(
                    lobbySessionId,
                    playerId,
                    heroIds[2],
                    GameSessionStatus.Lobby,
                    now.AddHours(-5)
                )
            );
            await context.SaveChangesAsync();
        });
        HttpClient client = Client(operatorId, OpsRoles);

        HttpResponseMessage response = await client.GetAsync(
            StuckListUrl,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        ReportResponse? report = await response.Content.ReadFromJsonAsync<ReportResponse>(
            TestContext.Current.CancellationToken
        );
        report!.InactivityThresholdMinutes.Should().Be(240);
        report
            .Sessions.Should()
            .ContainSingle(session => session.SessionId == stuckSessionId)
            .Which.BlockedHeroIds.Should()
            .Equal(heroIds[0]);
        report.Sessions.Should().NotContain(session => session.SessionId == freshSessionId);
        report.Sessions.Should().NotContain(session => session.SessionId == lobbySessionId);
        await fixture.AssertAsync(context =>
            context.Players.Any(player => player.ExternalUserId == operatorId).Should().BeFalse()
        );
    }

    [Fact]
    public async Task Repair_StuckSession_FailsItTracesTheOperatorAndReleasesTheHero()
    {
        string operatorId = Guid.NewGuid().ToString();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        (Guid playerId, Guid[] heroIds) = await SeedPlayerWithHeroesAsync(1);
        Guid heroId = heroIds[0];
        Guid sessionId = Guid.NewGuid();
        await fixture.SeedAsync(async context =>
        {
            context.Add(
                Session(sessionId, playerId, heroId, GameSessionStatus.Active, now.AddHours(-5))
            );
            await context.SaveChangesAsync();
        });
        HttpClient client = Client(operatorId, OpsRoles);

        HttpResponseMessage response = await client.PostAsJsonAsync(
            RepairUrl(sessionId),
            new { reason = "Dungeon outage INC-42" },
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        RepairResponse? repair = await response.Content.ReadFromJsonAsync<RepairResponse>(
            TestContext.Current.CancellationToken
        );
        repair!.PreviousStatus.Should().Be("Active");
        repair.RepairedBy.Should().Be($"operator:{operatorId}");
        repair.Session.State.Should().Be("Failed");
        await fixture.AssertAsync(context =>
        {
            GameSession session = context.GameSessions.Single(x => x.Id == sessionId);
            session.Status.Should().Be(GameSessionStatus.Failed);
            session.EndedAt.Should().NotBeNull();
            session.TerminationReason.Should().Be("OperatorRepair: Dungeon outage INC-42");
            context
                .GameSessionMembers.Single(x => x.SessionId == sessionId && x.HeroId == heroId)
                .LeftAt.Should()
                .NotBeNull();
            GameSessionTransition transition = context.GameSessionTransitions.Single(x =>
                x.SessionId == sessionId && x.TargetStatus == GameSessionStatus.Failed
            );
            transition.SourceStatus.Should().Be(GameSessionStatus.Active);
            transition.Actor.Should().Be($"operator:{operatorId}");
            transition.Cause.Should().Be("OperatorRepair: Dungeon outage INC-42");
            context.Players.Any(player => player.ExternalUserId == operatorId).Should().BeFalse();
        });

        // The hero is free again: a new lobby can take it (the unique active-member index is released).
        Func<Task> reuse = () =>
            fixture.SeedAsync(async context =>
            {
                context.Add(
                    Session(Guid.NewGuid(), playerId, heroId, GameSessionStatus.Lobby, now)
                );
                await context.SaveChangesAsync();
            });

        await reuse.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Repair_RecentlyActiveSession_Returns409AndChangesNothing()
    {
        string operatorId = Guid.NewGuid().ToString();
        (Guid playerId, Guid[] heroIds) = await SeedPlayerWithHeroesAsync(1);
        Guid sessionId = Guid.NewGuid();
        await fixture.SeedAsync(async context =>
        {
            context.Add(
                Session(
                    sessionId,
                    playerId,
                    heroIds[0],
                    GameSessionStatus.Active,
                    DateTimeOffset.UtcNow
                )
            );
            await context.SaveChangesAsync();
        });
        HttpClient client = Client(operatorId, OpsRoles);

        HttpResponseMessage response = await client.PostAsJsonAsync(
            RepairUrl(sessionId),
            new { reason = "Dungeon outage" },
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        await fixture.AssertAsync(context =>
            context
                .GameSessions.Single(x => x.Id == sessionId)
                .Status.Should()
                .Be(GameSessionStatus.Active)
        );
    }

    [Fact]
    public async Task Repair_LobbySession_Returns409()
    {
        string operatorId = Guid.NewGuid().ToString();
        (Guid playerId, Guid[] heroIds) = await SeedPlayerWithHeroesAsync(1);
        Guid sessionId = Guid.NewGuid();
        await fixture.SeedAsync(async context =>
        {
            context.Add(
                Session(
                    sessionId,
                    playerId,
                    heroIds[0],
                    GameSessionStatus.Lobby,
                    DateTimeOffset.UtcNow.AddHours(-5)
                )
            );
            await context.SaveChangesAsync();
        });
        HttpClient client = Client(operatorId, OpsRoles);

        HttpResponseMessage response = await client.PostAsJsonAsync(
            RepairUrl(sessionId),
            new { reason = "Dungeon outage" },
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Repair_BlankReason_Returns422AndChangesNothing()
    {
        string operatorId = Guid.NewGuid().ToString();
        (Guid playerId, Guid[] heroIds) = await SeedPlayerWithHeroesAsync(1);
        Guid sessionId = Guid.NewGuid();
        await fixture.SeedAsync(async context =>
        {
            context.Add(
                Session(
                    sessionId,
                    playerId,
                    heroIds[0],
                    GameSessionStatus.Active,
                    DateTimeOffset.UtcNow.AddHours(-5)
                )
            );
            await context.SaveChangesAsync();
        });
        HttpClient client = Client(operatorId, OpsRoles);

        HttpResponseMessage response = await client.PostAsJsonAsync(
            RepairUrl(sessionId),
            new { reason = "   " },
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be((HttpStatusCode)422);
        await fixture.AssertAsync(context =>
            context
                .GameSessions.Single(x => x.Id == sessionId)
                .Status.Should()
                .Be(GameSessionStatus.Active)
        );
    }

    [Fact]
    public async Task Repair_UnknownSession_Returns404()
    {
        HttpClient client = Client(Guid.NewGuid().ToString(), OpsRoles);

        HttpResponseMessage response = await client.PostAsJsonAsync(
            RepairUrl(Guid.NewGuid()),
            new { reason = "Dungeon outage" },
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Repair_WithoutOpsRole_Returns403AndChangesNothing()
    {
        (Guid playerId, Guid[] heroIds) = await SeedPlayerWithHeroesAsync(1);
        Guid sessionId = Guid.NewGuid();
        await fixture.SeedAsync(async context =>
        {
            context.Add(
                Session(
                    sessionId,
                    playerId,
                    heroIds[0],
                    GameSessionStatus.Active,
                    DateTimeOffset.UtcNow.AddHours(-5)
                )
            );
            await context.SaveChangesAsync();
        });
        HttpClient client = Client(Guid.NewGuid().ToString(), "player");

        HttpResponseMessage response = await client.PostAsJsonAsync(
            RepairUrl(sessionId),
            new { reason = "Dungeon outage" },
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await fixture.AssertAsync(context =>
            context
                .GameSessions.Single(x => x.Id == sessionId)
                .Status.Should()
                .Be(GameSessionStatus.Active)
        );
    }

    /// <summary>The fixture client, with the caller identity headers replaced by the test's own.</summary>
    private HttpClient Client(string? userId, string? roles)
    {
        HttpClient client = fixture.HttpClient;
        client.DefaultRequestHeaders.Remove("X-User-Id");
        if (userId is not null)
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-User-Id", userId);
        if (roles is not null)
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Roles", roles);
        return client;
    }

    private static string RepairUrl(Guid sessionId) =>
        $"/api/player/v1/ops/sessions/{sessionId}/repair";

    private async Task<(Guid PlayerId, Guid[] HeroIds)> SeedPlayerWithHeroesAsync(int heroCount)
    {
        Guid playerId = Guid.NewGuid();
        string classCode = $"ops-test-{playerId:N}";
        Guid[] heroIds = Enumerable.Range(1, heroCount).Select(_ => Guid.NewGuid()).ToArray();
        await fixture.SeedAsync(async context =>
        {
            context.Add(
                new PlayerEntity
                {
                    Id = playerId,
                    DisplayName = "ops-test-player",
                    AccountStatus = "Active",
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
            context.Add(
                new HeroClass
                {
                    Code = classCode,
                    Label = "Ops test",
                    BaseHealth = 1,
                }
            );
            context.AddRange(
                heroIds.Select(
                    (heroId, index) =>
                        new Hero
                        {
                            Id = heroId,
                            PlayerId = playerId,
                            ClassCode = classCode,
                            Name = $"Ops hero {index + 1}",
                            CreatedAt = DateTimeOffset.UtcNow,
                        }
                )
            );
            await context.SaveChangesAsync();
        });
        return (playerId, heroIds);
    }

    private static GameSession Session(
        Guid sessionId,
        Guid playerId,
        Guid heroId,
        GameSessionStatus status,
        DateTimeOffset lastActiveAt
    )
    {
        bool isLobby = status == GameSessionStatus.Lobby;
        return new GameSession
        {
            Id = sessionId,
            CreatorPlayerId = playerId,
            Status = status,
            Mode = "Solo",
            DungeonRunId = isLobby ? null : Guid.NewGuid(),
            StartedAt = isLobby ? null : lastActiveAt,
            LastActiveAt = lastActiveAt,
            Members =
            [
                new GameSessionMember
                {
                    SessionId = sessionId,
                    HeroId = heroId,
                    MemberStatus = GameSessionMemberStatus.Active,
                    JoinedAt = DateTimeOffset.UtcNow,
                },
            ],
        };
    }

    private sealed record ReportResponse(
        int InactivityThresholdMinutes,
        int TotalCount,
        IReadOnlyList<SummaryResponse> Sessions
    );

    private sealed record SummaryResponse(
        Guid SessionId,
        string Status,
        IReadOnlyList<Guid> BlockedHeroIds
    );

    private sealed record RepairResponse(
        string PreviousStatus,
        string RepairedBy,
        SessionResponse Session
    );

    private sealed record SessionResponse(Guid SessionId, string State, string? FailureReason);
}
