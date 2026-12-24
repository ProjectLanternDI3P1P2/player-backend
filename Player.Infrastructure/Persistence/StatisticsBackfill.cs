using Microsoft.EntityFrameworkCore;
using Player.Application.Statistics;
using Player.Domain.Entities;

namespace Player.Infrastructure.Persistence;

/// <summary>One-shot import of existing heroes. Each committed batch can be safely replayed.</summary>
public static class StatisticsBackfill
{
    public static async Task<int> RunAsync(PlayerDbContext db, CancellationToken token)
    {
        Guid cursor = Guid.Empty;
        int inserted = 0;
        while (true)
        {
            // Hero creation uses the hero ID as its delivery key. Skip live creations and
            // completed imports, even when the publisher has already sent their messages.
            var heroes = await db
                .Heroes.AsNoTracking()
                .Where(h =>
                    h.Id.CompareTo(cursor) > 0
                    && !h.IsDeleted
                    && h.Player.AnonymizedAt == null
                    && h.DungeonLevel > 0
                    && (
                        h.ClassCode == "warrior" || h.ClassCode == "shaman" || h.ClassCode == "mage"
                    )
                    && !db.OutboxMessages.Any(m => m.MessageId == h.Id)
                )
                .OrderBy(h => h.Id)
                .Take(250)
                .ToListAsync(token);
            if (heroes.Count == 0)
                return inserted;

            DateTimeOffset observed = DateTimeOffset.UtcNow;
            var messages = new List<OutboxMessage>();
            foreach (Hero hero in heroes)
            {
                if (hero.CreatedAt > DateTimeOffset.UnixEpoch && hero.CreatedAt <= observed)
                    messages.Add(StatisticsMessages.Created(hero, initialDungeonLevel: null));
                messages.Add(StatisticsMessages.Baseline(hero, observed));
            }

            // Undated heroes only have a baseline. Preserve its original observation time.
            Guid[] ids = messages.Select(m => m.MessageId).ToArray();
            var existing = await db
                .OutboxMessages.Where(m => ids.Contains(m.MessageId))
                .Select(m => m.MessageId)
                .ToHashSetAsync(token);
            db.OutboxMessages.AddRange(messages.Where(m => !existing.Contains(m.MessageId)));
            inserted += await db.SaveChangesAsync(token);
            db.ChangeTracker.Clear();
            cursor = heroes[^1].Id;
        }
    }
}
