using Dungeon.Contracts.V1;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.Extensions.Options;
using Player.Application.Ports;
using Player.Application.Statistics;
using Player.Domain.Exceptions;
using Player.Infrastructure.Grpc.Configuration;

namespace Player.Infrastructure.Grpc.Clients;

/// <summary>gRPC implementation of the application port used to start Dungeon-owned runs.</summary>
public sealed class DungeonGrpcClient(
    DungeonRunService.DungeonRunServiceClient client,
    IOptions<DungeonGrpcClientOptions> options
) : IDungeonClient, IDungeonRunAbandoner
{
    public async Task<DungeonRun> StartRunAsync(
        DungeonRunStart start,
        CancellationToken cancellationToken
    )
    {
        var request = new CreateDungeonRunRequest
        {
            CommandId = start.CommandId.ToString(),
            GameSessionId = start.SessionId.ToString(),
            RequestedByPlayerId = start.RequestedByPlayerId.ToString(),
            CreatorPlayerId = start.CreatorPlayerId.ToString(),
            DungeonLevel = start.DungeonLevel,
            Seed = start.Seed ?? string.Empty,
        };
        request.Participants.Add(
            start.Participants.Select(participant => new DungeonRunParticipant
            {
                HeroId = participant.HeroId.ToString(),
                PlayerId = participant.PlayerId.ToString(),
            })
        );

        if (start.Roster is { } roster)
        {
            var fields = new CreateRunFields
            {
                Origin = start.MatchmakingGroupId.HasValue ? "matchmaking" : "manual",
            };
            if (start.MatchmakingGroupId is { } groupId)
                fields.MatchmakingGroupId = groupId.ToString("D");
            request.MergeFrom(fields.ToByteArray());
            foreach (DungeonRunParticipant participant in request.Participants)
            {
                DungeonHeroSnapshot member = roster.Single(item =>
                    item.HeroId == Guid.Parse(participant.HeroId)
                );
                var snapshot = new RunMemberFields
                {
                    ClassCode = member.ClassCode,
                    HeroLevelAtStart = checked((uint)member.HeroLevel),
                    DungeonLevelAtStart = checked((uint)member.DungeonLevel),
                };
                participant.MergeFrom(snapshot.ToByteArray());
            }
        }

        try
        {
            CreateDungeonRunResponse response = await client.CreateDungeonRunAsync(
                request,
                new CallOptions(
                    deadline: DateTime.UtcNow.AddSeconds(options.Value.TimeoutSeconds),
                    cancellationToken: cancellationToken
                )
            );

            // An older Dungeon always plays level one. For a retry, trust the
            // persisted run level returned by Dungeon, even if the request changed.
            return new DungeonRun(
                Guid.Parse(response.RunId),
                response.Seed,
                response.HasDungeonLevel ? response.DungeonLevel : 1
            );
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.DeadlineExceeded)
        {
            throw new TimeoutException(
                "Dungeon did not respond before the configured deadline.",
                exception
            );
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.Unavailable)
        {
            throw new HttpRequestException("Dungeon is unavailable.", exception);
        }
    }

    public async Task<bool> AbandonRunAsync(
        Guid sessionId,
        Guid runId,
        CancellationToken cancellationToken
    )
    {
        AbandonDungeonRunResponse response = await client.AbandonDungeonRunAsync(
            new AbandonDungeonRunRequest
            {
                GameSessionId = sessionId.ToString(),
                RunId = runId.ToString(),
            },
            new CallOptions(
                deadline: DateTime.UtcNow.AddSeconds(options.Value.TimeoutSeconds),
                cancellationToken: cancellationToken
            )
        );
        return response.Abandoned;
    }

    public async Task<DungeonDeparture> LeaveRunAsync(
        Guid sessionId,
        Guid runId,
        Guid playerId,
        CancellationToken cancellationToken
    )
    {
        try
        {
            LeaveDungeonRunResponse response = await client.LeaveDungeonRunAsync(
                new LeaveDungeonRunRequest
                {
                    GameSessionId = sessionId.ToString(),
                    RunId = runId.ToString(),
                    PlayerId = playerId.ToString(),
                },
                new CallOptions(
                    deadline: DateTime.UtcNow.AddSeconds(options.Value.TimeoutSeconds),
                    cancellationToken: cancellationToken
                )
            );
            var fields = LeaveRunFields.Parser.ParseFrom(response.ToByteArray());
            return new DungeonDeparture(response.Left, fields.EffectiveAt?.ToDateTimeOffset());
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.FailedPrecondition)
        {
            throw new ConflictException("Finish the fight before leaving the run.");
        }
    }
}
