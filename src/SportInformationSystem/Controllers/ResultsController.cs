using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Data;
using SportInformationSystem.Models;

namespace SportInformationSystem.Controllers;

public sealed class ResultsController(SportDb db) : Controller
{
    private string? Role => User.Role();
    private int PersonId => User.PersonId();

    public async Task<IActionResult> Index(ResultFilter filter)
    {

        var athletes = Role == Workspace.Coach ? await EligibleAthletes().OrderBy(x => x.LastName)
            .ThenBy(x => x.FirstName).ToListAsync() : [];
        var results = VisibleResults();
        if (filter.AthleteId > 0 && Role == Workspace.Coach)
            results = results.Where(x => x.AthleteId == filter.AthleteId);
        if (Role != Workspace.Coach && !string.IsNullOrWhiteSpace(filter.AthleteName))
        {
            var name = filter.AthleteName.Trim();
            results = results.Where(x => x.AthleteName.Contains(name));
        }
        if (filter.SportId > 0) results = results.Where(x => x.SportId == filter.SportId);
        if (filter.DisciplineId > 0)
            results = results.Where(x => x.DisciplineId == filter.DisciplineId);
        if (filter.Category is { } category) results = results.Where(x => x.Category == category);
        if (filter.From is { } from) results = results.Where(x => x.Date >= from);
        if (filter.To is { } to) results = results.Where(x => x.Date <= to);
        if (filter.From > filter.To)
            ModelState.AddModelError(nameof(filter.To), "Конец периода должен быть не раньше начала.");
        var rows = ModelState.IsValid
            ? await results.Include(x => x.Record).OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).ToListAsync()
            : [];

        return View(new ResultsPage(filter, rows, athletes,
            await db.Sports.AsNoTracking().OrderBy(x => x.Name).ToListAsync(),
            await Disciplines().ToListAsync(), Role == Workspace.Coach));
    }

    public async Task<IActionResult> Records(bool currentOnly = true, int disciplineId = 0, CompetitionCategory? category = null)
    {

        var visible = VisibleResults();
        var query = db.Records.AsNoTracking().Include(x => x.SportResult)
            .Where(x => visible.Any(result => result.Id == x.SportResultId));
        if (currentOnly) query = query.Where(x => x.Current);
        if (disciplineId > 0) query = query.Where(x => x.DisciplineId == disciplineId);
        if (category is not null) query = query.Where(x => x.Category == category);
        return View(new RecordsPage(currentOnly,
            await query.OrderByDescending(x => x.RegisteredAt).ThenByDescending(x => x.Id).ToListAsync(),
            await Disciplines().ToListAsync(), disciplineId, category));
    }

    [Authorize(Roles = Workspace.Admin)]
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        return View(await Editor(new ResultInput()));
    }

    [Authorize(Roles = Workspace.Admin)]
    [HttpPost]
    public async Task<IActionResult> Create(ResultInput input)
    {


        await using var transaction = await db.BeginWriteAsync();
        if (!CompetitionCategories.Classified.Contains(input.Category))
            ModelState.AddModelError(nameof(input.Category), "Выберите мужской или женский зачёт.");

        var athlete = await CompetitionAthletes().SingleOrDefaultAsync(x => x.Id == input.AthleteId);
        if (athlete is null || athlete.Category != input.Category)
            ModelState.AddModelError(nameof(input.AthleteId), "Выберите спортсмена выбранной категории.");

        var discipline = await Disciplines().SingleOrDefaultAsync(x => x.Id == input.DisciplineId && x.Active && x.Sport.Active);
        if (discipline is null)
            ModelState.AddModelError(nameof(input.DisciplineId), "Выберите активную дисциплину.");

        var value = 0m;
        if (discipline is not null)
        {
            var isDuration = ResultValue.IsDuration(discipline.Unit);
            var validValue = isDuration && input.HasDurationParts
                ? ResultValue.TryParseDuration(input, out value)
                : ResultValue.TryParseNumber(input.Value, out value);
            if (!validValue)
            {
                var message = isDuration
                    ? "Укажите время больше нуля. Минуты и секунды должны быть меньше 60."
                    : "Введите положительное число с точностью до 6 знаков после запятой.";
                ModelState.AddModelError(nameof(input.Value), message);
            }
        }

        var competition = await FindCompetition(input);
        Team? team = null;
        if (athlete is not null && discipline is not null && competition is not null && input.TeamId > 0)
        {
            team = await CompetitionTeams().SingleOrDefaultAsync(x => x.Id == input.TeamId
                && x.National == competition.International
                && x.Sports.Any(sport => sport.Id == discipline.SportId)
                && db.Athletes.Any(a => a.Id == athlete.Id && a.Teams.Contains(x)));
            if (team is null)
                ModelState.AddModelError(nameof(input.TeamId), competition.International
                    ? "Выберите сборную спортсмена для этой дисциплины."
                    : "Выберите российский клуб спортсмена для этой дисциплины.");
        }
        if (!ModelState.IsValid)
            return View(await Editor(input));

        var result = new SportResult
        {
            AthleteId = athlete!.Id, AthleteName = athlete.FullName,
            TeamId = team!.Id, TeamName = team.Name, CountryId = team.CountryId, CountryName = team.Country.Name,
            SportId = discipline!.SportId, SportName = discipline.Sport.Name,
            DisciplineId = discipline.Id, DisciplineName = discipline.Name, Unit = discipline.Unit,
            Competition = competition!, CompetitionName = competition!.Name, Venue = competition.Venue,
            Date = competition.Date, Value = value, Category = input.Category
        };
        var previous = await db.Records.Include(x => x.SportResult)
            .SingleOrDefaultAsync(x => x.DisciplineId == discipline.Id && x.Category == input.Category && x.Current);
        var isRecord = previous is null || (discipline.LowerIsBetter ? value < previous.Value : value > previous.Value);
        if (isRecord && previous is not null)
        {
            previous.Current = false;
            await db.SaveChangesAsync();
        }

        db.Results.Add(result);
        if (isRecord)
            db.Records.Add(new Record
            {
                DisciplineId = discipline.Id, SportResult = result, Category = input.Category, RegisteredAt = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["Notice"] = isRecord ? "Результат сохранён. Зарегистрирован новый рекорд." : "Результат сохранён.";
        return RedirectToAction(nameof(Index));
    }

    private IQueryable<Athlete> EligibleAthletes()
    {
        var coachId = PersonId;
        return db.Athletes.AsNoTracking().Where(athlete => athlete.Teams.Any(team =>
            team.Active && team.Country.Active && db.Coaches.Any(coach => coach.Id == coachId && coach.Teams.Contains(team))));
    }

    private IQueryable<SportResult> VisibleResults()
    {
        var results = db.Results.AsNoTracking();
        if (Role != Workspace.Coach) return results;

        var athletes = EligibleAthletes().Select(athlete => athlete.Id);
        return results.Where(x => athletes.Contains(x.AthleteId));
    }

    private IOrderedQueryable<Discipline> Disciplines() =>
        db.Disciplines.AsNoTracking().Include(x => x.Sport).OrderBy(x => x.Sport.Name).ThenBy(x => x.Name);

    private IQueryable<Team> CompetitionTeams() =>
        db.Teams.AsNoTracking().Include(x => x.Country).Include(x => x.Sports)
            .Where(x => x.Active && x.Country.Active
                && (x.National || x.Country.Code == Country.RussianCode || x.Country.Code == Country.RussianAlpha2Code));

    private IQueryable<Athlete> CompetitionAthletes()
    {
        var teamIds = CompetitionTeams().Select(x => x.Id);
        return db.Athletes.AsNoTracking().Where(x => x.Active && x.Teams.Any(team => teamIds.Contains(team.Id)));
    }

    private async Task<ResultEditor> Editor(ResultInput input) => new(input,
        await CompetitionAthletes().Where(x => x.Category != CompetitionCategory.Unspecified).Include(x => x.Teams).OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ToListAsync(),
        await Disciplines().Where(x => x.Active && x.Sport.Active).ToListAsync(),
        await db.Competitions.AsNoTracking().Where(x => x.Active).OrderByDescending(x => x.Date).ThenBy(x => x.Name).ToListAsync(),
        await CompetitionTeams().OrderBy(x => x.Name).ToListAsync());

    private async Task<Competition?> FindCompetition(ResultInput input)
    {
        if (input.CompetitionId != 0)
        {
            var existing = await db.Competitions.SingleOrDefaultAsync(x => x.Id == input.CompetitionId && x.Active);
            if (existing is null)
                ModelState.AddModelError(nameof(input.CompetitionId), "Соревнование недоступно.");
            else if (existing.Date > DateOnly.FromDateTime(DateTime.Today))
                ModelState.AddModelError(nameof(input.CompetitionId), "Соревнование ещё не состоялось.");
            return existing;
        }

        var name = input.CompetitionName?.Trim();
        var venue = input.Venue?.Trim();
        if (string.IsNullOrEmpty(name)) ModelState.AddModelError(nameof(input.CompetitionName), "Введите название.");
        if (string.IsNullOrEmpty(venue)) ModelState.AddModelError(nameof(input.Venue), "Введите место.");
        if (input.CompetitionDate is not { } date || date.Year < 1800 || date > DateOnly.FromDateTime(DateTime.Today))
            ModelState.AddModelError(nameof(input.CompetitionDate), "Укажите прошедшую или сегодняшнюю дату.");
        if (!ModelState.IsValid) return null;

        var competition = await db.Competitions.SingleOrDefaultAsync(x =>
            x.Name == name && x.Venue == venue && x.Date == input.CompetitionDate);
        if (competition is { Active: false })
            ModelState.AddModelError(nameof(input.CompetitionName), "Такое соревнование деактивировано.");
        if (competition is not null && competition.International != input.International)
            ModelState.AddModelError(nameof(input.International), "Соревнование уже существует с другим уровнем. Выберите его из списка.");
        return competition ?? new Competition
        {
            Name = name!, Venue = venue!, Date = input.CompetitionDate!.Value, International = input.International
        };
    }

}
