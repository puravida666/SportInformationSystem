// Обработка зависимостей при удалении записей справочника.
using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Models;

namespace SportInformationSystem.Data;

internal sealed class CatalogRemoval
{
    private readonly SportDb db;
    private readonly CatalogItem item;
    private readonly IQueryable<Team> teams;
    private readonly IQueryable<Discipline> disciplines;
    private readonly IQueryable<SportResult> results;
    private readonly IQueryable<Record> records;
    private readonly IQueryable<Dictionary<string, object>> teamSports;
    private readonly IQueryable<Dictionary<string, object>> athleteTeams;
    private readonly IQueryable<Dictionary<string, object>> coachTeams;
    private readonly IQueryable<StaffAccount> accounts;

    // Определяет связанные записи по типу удаляемого объекта.
    public CatalogRemoval(SportDb db, CatalogItem item)
    {
        this.db = db;
        this.item = item;
        var id = item.Id;
        teams = item switch
        {
            Team => db.Teams.Where(x => x.Id == id),
            Country => db.Teams.Where(x => x.CountryId == id),
            _ => db.Teams.Where(x => false)
        };
        disciplines = item switch
        {
            Sport => db.Disciplines.Where(x => x.SportId == id),
            Discipline => db.Disciplines.Where(x => x.Id == id),
            _ => db.Disciplines.Where(x => false)
        };
        var teamIds = teams.Select(x => x.Id);
        var disciplineIds = disciplines.Select(x => x.Id);
        results = item switch
        {
            Sport => db.Results.Where(x => x.SportId == id || disciplineIds.Contains(x.DisciplineId)),
            Discipline => db.Results.Where(x => x.DisciplineId == id),
            Country => db.Results.Where(x => x.CountryId == id || teamIds.Contains(x.TeamId)),
            Team => db.Results.Where(x => x.TeamId == id),
            Athlete => db.Results.Where(x => x.AthleteId == id),
            Coach => db.Results.Where(x => x.CoachId == id),
            Competition => db.Results.Where(x => x.CompetitionId == id),
            _ => throw new ArgumentOutOfRangeException(nameof(item))
        };

        var resultIds = results.Select(x => x.Id);
        records = db.Records.Where(x => resultIds.Contains(x.SportResultId) || disciplineIds.Contains(x.DisciplineId));

        var sports = db.Set<Dictionary<string, object>>("TeamSport");
        teamSports = item is Sport
            ? sports.Where(x => EF.Property<int>(x, "SportsId") == id)
            : sports.Where(x => teamIds.Contains(EF.Property<int>(x, "TeamId")));

        var athletes = db.Set<Dictionary<string, object>>("AthleteTeam");
        athleteTeams = item is Athlete
            ? athletes.Where(x => EF.Property<int>(x, "AthleteId") == id)
            : athletes.Where(x => teamIds.Contains(EF.Property<int>(x, "TeamsId")));

        var coaches = db.Set<Dictionary<string, object>>("CoachTeam");
        coachTeams = item is Coach
            ? coaches.Where(x => EF.Property<int>(x, "CoachId") == id)
            : coaches.Where(x => teamIds.Contains(EF.Property<int>(x, "TeamsId")));

        accounts = item is Coach ? db.StaffAccounts.Where(x => x.CoachId == id) : db.StaffAccounts.Where(x => false);
    }

    // Подсчитывает зависимости для страницы подтверждения.
    public async Task<CatalogDeletion> PreviewAsync(CatalogSection section) =>
        new(section, item.Id, CatalogSection.Caption(item), new CatalogDeletionCounts
        {
            Teams = item is Country ? await teams.CountAsync() : 0,
            Disciplines = item is Sport ? await disciplines.CountAsync() : 0,
            Results = await results.CountAsync(),
            Records = await records.CountAsync(),
            TeamSports = await teamSports.CountAsync(),
            AthleteTeams = await athleteTeams.CountAsync(),
            CoachTeams = await coachTeams.CountAsync(),
            Accounts = item is Coach ? await accounts.CountAsync() : 0
        });

    // The caller holds the shared write lock for all catalog and record changes.
    // Удаляет зависимости в нужном порядке и восстанавливает действующие рекорды.
    public async Task DeleteAsync(CatalogDeletionCounts counts)
    {
        var affectedCategories = counts.Records > 0
            ? await records.Where(x => x.Current).Select(x => new { x.DisciplineId, x.Category }).Distinct().ToListAsync()
            : [];

        if (counts.Records > 0) await records.ExecuteDeleteAsync();
        if (counts.Results > 0) await results.ExecuteDeleteAsync();
        if (counts.TeamSports > 0) await teamSports.ExecuteDeleteAsync();
        if (counts.AthleteTeams > 0) await athleteTeams.ExecuteDeleteAsync();
        if (counts.CoachTeams > 0) await coachTeams.ExecuteDeleteAsync();
        if (counts.Accounts > 0) await accounts.ExecuteDeleteAsync();

        var id = item.Id;
        switch (item)
        {
            case Sport:
                await disciplines.ExecuteDeleteAsync();
                await db.Sports.Where(x => x.Id == id).ExecuteDeleteAsync();
                break;
            case Discipline:
                await disciplines.ExecuteDeleteAsync();
                break;
            case Country:
                await teams.ExecuteDeleteAsync();
                await db.Countries.Where(x => x.Id == id).ExecuteDeleteAsync();
                break;
            case Team:
                await teams.ExecuteDeleteAsync();
                break;
            case Coach:
                await db.Coaches.Where(x => x.Id == id).ExecuteDeleteAsync();
                break;
            case Athlete:
                await db.Athletes.Where(x => x.Id == id).ExecuteDeleteAsync();
                break;
            case Competition:
                await db.Competitions.Where(x => x.Id == id).ExecuteDeleteAsync();
                break;
        }

        foreach (var category in affectedCategories)
        {
            var best = await db.Results.Include(x => x.Record)
                .Where(x => x.DisciplineId == category.DisciplineId && x.Category == category.Category)
                .OrderBy(x => x.Discipline.LowerIsBetter ? x.Value : -x.Value).ThenBy(x => x.Id)
                .FirstOrDefaultAsync();
            if (best is null) continue;
            if (best.Record is { } record)
                record.Current = true;
            else
                db.Records.Add(new Record
                {
                    DisciplineId = category.DisciplineId, Category = category.Category,
                    SportResultId = best.Id, RegisteredAt = DateTimeOffset.UtcNow
                });
        }

        if (affectedCategories.Count > 0) await db.SaveChangesAsync();
    }
}
