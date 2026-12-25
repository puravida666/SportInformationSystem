using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Models;

namespace SportInformationSystem.Data;

// Все вызовы выполняются внутри транзакции записи, включая первый пересчёт старой базы.
internal static class RecordHistory
{
    // В порядке добавления находит каждое строгое улучшение и отмечает действующий рекорд.
    public static async Task RebuildAsync(SportDb db, int competitionId, int disciplineId, CompetitionCategory category)
    {
        var records = db.Records.Where(x => x.CompetitionId == competitionId && x.DisciplineId == disciplineId && x.Category == category);
        await records.Where(x => x.Current).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Current, false));

        var existing = await records.AsNoTracking().ToDictionaryAsync(x => x.SportResultId);
        if (!await db.Results.AnyAsync(x => x.CompetitionId == competitionId
            && x.DisciplineId == disciplineId && x.Category == category)) return;
        var lowerIsBetter = await db.Disciplines.Where(x => x.Id == disciplineId)
            .Select(x => x.LowerIsBetter).SingleAsync();
        var candidates = await db.Results.AsNoTracking()
            .Where(x => x.CompetitionId == competitionId && x.DisciplineId == disciplineId && x.Category == category).OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.Value }).ToListAsync();

        decimal? best = null;
        int? leader = null;
        foreach (var candidate in candidates)
        {
            if (best is not null && (lowerIsBetter ? candidate.Value >= best : candidate.Value <= best))
                continue;

            best = candidate.Value;
            leader = candidate.Id;
            if (!existing.Remove(candidate.Id))
                db.Records.Add(new Record
                {
                    CompetitionId = competitionId, DisciplineId = disciplineId, Category = category, SportResultId = candidate.Id,
                    Current = false, RegisteredAt = DateTimeOffset.UtcNow
                });
        }

        if (existing.Count > 0)
        {
            var obsolete = existing.Values.Select(x => x.Id).ToArray();
            await records.Where(x => obsolete.Contains(x.Id)).ExecuteDeleteAsync();
        }

        await db.SaveChangesAsync();
        if (leader is { } resultId)
            await records.Where(x => x.SportResultId == resultId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Current, true));
    }
}
