using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Player.Infrastructure.Persistence;
using Reward.Contracts.V1;

namespace Player.Presentation.Grpc.Services;

/// <summary>Reward checks run participation or reads the owner ID, level and class of the caller's active hero.</summary>
public sealed class RewardPlayerGrpcService(PlayerDbContext db)
    : RewardPlayerService.RewardPlayerServiceBase
{
    // The same client checks membership for the group rewards screen. Use the
    // participants frozen at start, including those who have since left.
    public override async Task<GetRunParticipationReply> GetRunParticipation(
        GetRunParticipationRequest request,
        ServerCallContext context
    )
    {
        string subject = request.ExternalUserId.Trim();
        if (
            subject.Length == 0
            || !Guid.TryParse(request.DungeonRunId, out Guid runId)
            || runId == Guid.Empty
        )
            return new GetRunParticipationReply();

        Guid? playerId = await db
            .GameSessionMembers.Where(m =>
                m.DungeonRunId == runId
                && m.Hero.Player.ExternalUserId == subject
                && m.Hero.Player.AccountStatus == "Active"
                && m.Hero.Player.AnonymizedAt == null
            )
            .Select(m => (Guid?)m.Hero.PlayerId)
            .FirstOrDefaultAsync(context.CancellationToken);

        return playerId is null
            ? new GetRunParticipationReply()
            : new GetRunParticipationReply
            {
                IsParticipant = true,
                PlayerId = playerId.Value.ToString(),
            };
    }

    public override async Task<GetOwnedHeroReply> GetOwnedHero(
        GetOwnedHeroRequest request,
        ServerCallContext context
    )
    {
        string subject = request.ExternalUserId.Trim();
        if (
            subject.Length == 0
            || !Guid.TryParse(request.HeroId, out Guid heroId)
            || heroId == Guid.Empty
        )
            return new GetOwnedHeroReply();

        var hero = await db
            .Heroes.Where(h =>
                h.Id == heroId
                && !h.IsDeleted
                && h.Player.ExternalUserId == subject
                && h.Player.AnonymizedAt == null
                && h.Player.AccountStatus == "Active"
            )
            .Select(h => new
            {
                h.Level,
                h.ClassCode,
                h.PlayerId,
            })
            .SingleOrDefaultAsync(context.CancellationToken);

        return hero is null
            ? new GetOwnedHeroReply()
            : new GetOwnedHeroReply
            {
                IsOwner = true,
                PlayerId = hero.PlayerId.ToString("D"),
                Level = hero.Level,
                ClassTags = { hero.ClassCode },
            };
    }
}
