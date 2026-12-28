using MediatR;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.SignalR;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.AbandonSession;
using Player.Application.Features.GameSessionUseCase.ChangeSessionHero;
using Player.Application.Features.GameSessionUseCase.CreateSoloLobby;
using Player.Application.Features.GameSessionUseCase.GetSessionSnapshot;
using Player.Application.Features.GameSessionUseCase.JoinLobby;
using Player.Application.Features.GameSessionUseCase.KickMember;
using Player.Application.Features.GameSessionUseCase.LeaveLobby;
using Player.Application.Features.GameSessionUseCase.LeaveRun;
using Player.Application.Features.GameSessionUseCase.SetReady;
using Player.Application.Features.GameSessionUseCase.StartSession;
using Player.Application.Features.GameSessionUseCase.TransferOwnership;
using Player.Application.Features.MatchmakingUseCase;
using Player.Application.Features.MatchmakingUseCase.CancelMatchmaking;
using Player.Application.Features.MatchmakingUseCase.GetMatchmakingStatus;
using Player.Application.Features.MatchmakingUseCase.StartMatchmaking;
using Player.Presentation.Authentication;
using Player.Presentation.Grpc.Clients;

namespace Player.Presentation.Hubs;

/// <summary>Gameplay boundary for Player-owned lobbies and game sessions.</summary>
public sealed class PlayerHub(
    ISender sender,
    ICurrentPlayerResolver currentPlayer,
    LobbyEquipmentReader? equipment = null
) : HubBase
{
    public async Task<SessionCommandAcknowledgement> CreateSoloLobby(CreateSoloLobbyRequest command)
    {
        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send<GameSessionSnapshot>(
            new CreateSoloLobbyCommand(
                playerId,
                command.HeroId,
                command.DungeonSeed,
                command.CommandId
            ),
            Context.ConnectionAborted
        );
        await PublishSessionAsync(session);
        return SessionCommandAcknowledgement.Approve(session);
    }

    public async Task<SessionCommandAcknowledgement> GetSessionSnapshot(
        SessionSnapshotRequest request
    )
    {
        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send(
            new GetSessionSnapshotQuery(playerId, request.SessionId),
            Context.ConnectionAborted
        );
        if (request.IncludeEquipment && equipment is not null && session.State == "Lobby")
        {
            session = session with
            {
                Members = await Task.WhenAll(
                    session.Members.Select(hero =>
                        equipment.ReadAsync(hero, Context.ConnectionAborted)
                    )
                ),
            };
        }
        await AddCallerToGroupAsync(GroupName(session.SessionId));
        return SessionCommandAcknowledgement.Approve(session);
    }

    public async Task RefreshLobbyEquipment(LobbyEquipmentRefreshRequest request)
    {
        if (equipment is null)
            return;

        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send(
            new GetSessionSnapshotQuery(playerId, request.SessionId),
            Context.ConnectionAborted
        );
        if (session.State != "Lobby")
            return;

        var hero = session.Members.SingleOrDefault(member => member.PlayerId == playerId);
        if (hero is null)
            return;

        var updated = await equipment.ReadAsync(hero, Context.ConnectionAborted);
        if (updated.Equipment is null)
            return;

        await Clients
            .OthersInGroup(GroupName(session.SessionId))
            .SendAsync(
                nameof(LobbyEquipmentChanged),
                new LobbyEquipmentChanged(session.SessionId, hero.Id, updated.Equipment),
                Context.ConnectionAborted
            );
    }

    public async Task<SessionCommandAcknowledgement> StartSession(StartSessionRequest command)
    {
        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send<GameSessionSnapshot>(
            new StartSessionCommand(playerId, command.SessionId, command.CommandId),
            Context.ConnectionAborted
        );
        await PublishSessionAsync(session);
        return SessionCommandAcknowledgement.Approve(session);
    }

    public async Task<SessionCommandAcknowledgement> AbandonSession(SessionSnapshotRequest request)
    {
        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send<GameSessionSnapshot>(
            new AbandonSessionCommand(playerId, request.SessionId),
            Context.ConnectionAborted
        );
        await PublishSessionAsync(session);
        return SessionCommandAcknowledgement.Approve(session);
    }

    public async Task<SessionCommandAcknowledgement> LeaveRun(SessionSnapshotRequest request)
    {
        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send<GameSessionSnapshot>(
            new LeaveRunCommand(playerId, request.SessionId),
            Context.ConnectionAborted
        );
        await BroadcastToGroupAsync(
            GroupName(session.SessionId),
            nameof(SessionStateChanged),
            SessionStateChanged.From(session)
        );
        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            GroupName(session.SessionId),
            Context.ConnectionAborted
        );
        return SessionCommandAcknowledgement.Approve(session);
    }

    public async Task<SessionCommandAcknowledgement> ChangeSessionHero(
        ChangeSessionHeroRequest command
    )
    {
        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send<GameSessionSnapshot>(
            new ChangeSessionHeroCommand(
                playerId,
                command.SessionId,
                command.HeroId,
                command.CommandId
            ),
            Context.ConnectionAborted
        );
        await PublishSessionAsync(session);
        return SessionCommandAcknowledgement.Approve(session);
    }

    /// <summary>Joins a friend's lobby with the code the owner shared.</summary>
    public async Task<SessionCommandAcknowledgement> JoinLobby(JoinLobbyRequest command)
    {
        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send<GameSessionSnapshot>(
            new JoinLobbyCommand(playerId, command.InviteCode, command.HeroId, command.CommandId),
            Context.ConnectionAborted
        );
        await PublishSessionAsync(session);
        return SessionCommandAcknowledgement.Approve(session);
    }

    public async Task<SessionCommandAcknowledgement> LeaveLobby(LeaveLobbyRequest command)
    {
        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send<GameSessionSnapshot>(
            new LeaveLobbyCommand(playerId, command.SessionId, command.CommandId),
            Context.ConnectionAborted
        );
        // The others hear about it, then this connection stops listening to the lobby.
        await BroadcastToGroupAsync(
            GroupName(session.SessionId),
            nameof(SessionStateChanged),
            SessionStateChanged.From(session)
        );
        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            GroupName(session.SessionId),
            Context.ConnectionAborted
        );
        return SessionCommandAcknowledgement.Approve(session);
    }

    // shortcut: a removed player's other open connections stay in the lobby group until they
    // reconnect; the snapshots no longer list them. Track connections per player to cut them off.
    public async Task<SessionCommandAcknowledgement> KickMember(KickMemberRequest command)
    {
        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send<GameSessionSnapshot>(
            new KickMemberCommand(
                playerId,
                command.SessionId,
                command.TargetPlayerId,
                command.CommandId
            ),
            Context.ConnectionAborted
        );
        await PublishSessionAsync(session);
        return SessionCommandAcknowledgement.Approve(session);
    }

    public async Task<SessionCommandAcknowledgement> SetReady(SetReadyRequest command)
    {
        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send<GameSessionSnapshot>(
            new SetReadyCommand(playerId, command.SessionId, command.Ready, command.CommandId),
            Context.ConnectionAborted
        );
        await PublishSessionAsync(session);
        return SessionCommandAcknowledgement.Approve(session);
    }

    public async Task<SessionCommandAcknowledgement> TransferOwnership(
        TransferOwnershipRequest command
    )
    {
        Guid playerId = await ResolvePlayerIdAsync();
        GameSessionSnapshot session = await sender.Send<GameSessionSnapshot>(
            new TransferOwnershipCommand(
                playerId,
                command.SessionId,
                command.NewOwnerPlayerId,
                command.CommandId
            ),
            Context.ConnectionAborted
        );
        await PublishSessionAsync(session);
        return SessionCommandAcknowledgement.Approve(session);
    }

    /// <summary>
    /// Looks for other players of a similar rank. A found match arrives as <c>MatchFound</c> on the
    /// player's own group; the client then reads the lobby with <c>GetSessionSnapshot</c>.
    /// </summary>
    public async Task<MatchmakingAcknowledgement> StartMatchmaking(StartMatchmakingRequest command)
    {
        Guid playerId = await ResolvePlayerIdAsync();
        MatchmakingStatus status = await sender.Send<MatchmakingStatus>(
            new StartMatchmakingCommand(playerId, command.HeroId),
            Context.ConnectionAborted
        );
        await AddCallerToGroupAsync(PlayerGroupName(playerId));
        // The search lives as long as the connection that started it: a closed tab stops it.
        Context.Items[SearchingPlayerKey] = playerId;
        return MatchmakingAcknowledgement.Approve(status);
    }

    public async Task<MatchmakingAcknowledgement> CancelMatchmaking()
    {
        Guid playerId = await ResolvePlayerIdAsync();
        MatchmakingStatus status = await sender.Send<MatchmakingStatus>(
            new CancelMatchmakingCommand(playerId),
            Context.ConnectionAborted
        );
        Context.Items.Remove(SearchingPlayerKey);
        return MatchmakingAcknowledgement.Approve(status);
    }

    /// <summary>For a client that reloaded: is a search still running?</summary>
    public async Task<MatchmakingAcknowledgement> GetMatchmakingStatus()
    {
        Guid playerId = await ResolvePlayerIdAsync();
        MatchmakingStatus status = await sender.Send(
            new GetMatchmakingStatusQuery(playerId),
            Context.ConnectionAborted
        );
        await AddCallerToGroupAsync(PlayerGroupName(playerId));
        return MatchmakingAcknowledgement.Approve(status);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (
            Context.Items.TryGetValue(SearchingPlayerKey, out object? searching)
            && searching is Guid playerId
        )
        {
            try
            {
                await sender.Send<MatchmakingStatus>(
                    new CancelMatchmakingCommand(playerId),
                    CancellationToken.None
                );
            }
            catch (Exception)
            {
                // The search expires on its own; a failed cancel must not break the disconnect.
            }
        }

        await base.OnDisconnectedAsync(exception);
    }

    private async Task PublishSessionAsync(GameSessionSnapshot session)
    {
        string groupName = GroupName(session.SessionId);
        await AddCallerToGroupAsync(groupName);
        await BroadcastToGroupAsync(
            groupName,
            nameof(SessionStateChanged),
            SessionStateChanged.From(session)
        );
    }

    private Task<Guid> ResolvePlayerIdAsync() =>
        currentPlayer.ResolveAsync(
            Context.Features?.Get<IHttpContextFeature>()?.HttpContext,
            Context.ConnectionAborted
        );

    internal static string GroupName(Guid sessionId) => $"session:{sessionId}";

    /// <summary>Every connection of one player: where a found match is announced.</summary>
    internal static string PlayerGroupName(Guid playerId) => $"player:{playerId}";

    private const string SearchingPlayerKey = "player-hub:searching-player";
}

public sealed record CreateSoloLobbyRequest(Guid CommandId, Guid HeroId, string? DungeonSeed);

public sealed record StartSessionRequest(Guid CommandId, Guid SessionId);

public sealed record ChangeSessionHeroRequest(Guid CommandId, Guid SessionId, Guid HeroId);

public sealed record JoinLobbyRequest(Guid CommandId, string InviteCode, Guid HeroId);

public sealed record LeaveLobbyRequest(Guid CommandId, Guid SessionId);

public sealed record KickMemberRequest(Guid CommandId, Guid SessionId, Guid TargetPlayerId);

public sealed record SetReadyRequest(Guid CommandId, Guid SessionId, bool Ready);

public sealed record TransferOwnershipRequest(
    Guid CommandId,
    Guid SessionId,
    Guid NewOwnerPlayerId
);

public sealed record StartMatchmakingRequest(Guid HeroId);

public sealed record MatchmakingAcknowledgement(bool Accepted, MatchmakingStatus Status)
{
    public static MatchmakingAcknowledgement Approve(MatchmakingStatus status) => new(true, status);
}

/// <summary>Pushed to <c>player:{id}</c> when the matchmaker formed the player's lobby.</summary>
public sealed record MatchFound(Guid SessionId);

public sealed record SessionSnapshotRequest(Guid SessionId, bool IncludeEquipment = false);

public sealed record LobbyEquipmentRefreshRequest(Guid SessionId);

public sealed record LobbyEquipmentChanged(
    Guid SessionId,
    Guid HeroId,
    IReadOnlyList<SessionEquipmentItem> Equipment
);

public sealed record SessionCommandAcknowledgement(bool Accepted, SessionStateChanged? Session)
{
    public static SessionCommandAcknowledgement Approve(GameSessionSnapshot session) =>
        new(true, SessionStateChanged.From(session));
}

public sealed record SessionStateChanged(
    Guid SessionId,
    Guid CreatorPlayerId,
    string State,
    string Mode,
    IReadOnlyList<SessionHero> Members,
    Guid? DungeonRunId,
    string? DungeonSeed,
    string? FailureReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? LastActiveAt,
    DateTimeOffset? EndedAt,
    bool AlreadyExists,
    int? DungeonLevel = null,
    Guid OwnerPlayerId = default,
    string? InviteCode = null,
    int MaxMembers = 4
)
{
    public static SessionStateChanged From(GameSessionSnapshot session) =>
        new(
            session.SessionId,
            session.CreatorPlayerId,
            session.State,
            session.Mode,
            session.Members,
            session.DungeonRunId,
            session.DungeonSeed,
            session.FailureReason,
            session.CreatedAt,
            session.StartedAt,
            session.LastActiveAt,
            session.EndedAt,
            session.AlreadyExists,
            session.DungeonLevel,
            session.OwnerPlayerId,
            session.InviteCode,
            session.MaxMembers
        );
}
