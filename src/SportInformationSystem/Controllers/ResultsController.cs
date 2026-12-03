using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Data;
using SportInformationSystem.Models;

namespace SportInformationSystem.Controllers;

public sealed class ResultsController(SportDb db) : Controller
{
    private string? Role => HttpContext.Session.Role();
    private int PersonId => HttpContext.Session.PersonId();

    public async Task<IActionResult> Index(ResultFilter filter)
    {
        if (!await CanView()) return RedirectToAction("Index", "Home");

        var athletes = Role == Workspace.Coach ? await EligibleAthletes().OrderBy(x => x.LastName)
            .ThenBy(x => x.FirstName).ToListAsync() : [];
        var results = VisibleResults();
        if (filter.AthleteId > 0 && Role == Workspace.Coach)
            results = results.Where(x => x.AthleteId == filter.AthleteId);
        if (filter.SportId > 0) results = results.Where(x => x.SportId == filter.SportId);
        if (filter.DisciplineId > 0 && Role == Workspace.Coach)
            results = results.Where(x => x.DisciplineId == filter.DisciplineId);
        if (filter.From is { } from) results = results.Where(x => x.Date >= from);
        if (filter.To is { } to) results = results.Where(x => x.Date <= to);
        if (filter.From > filter.To)
            ModelState.AddModelError(nameof(filter.To), "Конец периода должен быть не раньше начала.");
        var rows = ModelState.IsValid
            ? await results.Include(x => x.Record).OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).ToListAsync()
            : [];

        return View(new ResultsPage(filter, rows, athletes,
            await db.Sports.AsNoTracking().OrderBy(x => x.Name).ToListAsync(),
            Role == Workspace.Coach ? await Disciplines().ToListAsync() : [], Role == Workspace.Coach));
    }

    public async Task<IActionResult> Records(bool currentOnly = true, int disciplineId = 0)
    {
        if (Role != Workspace.Admin && !await CanView()) return RedirectToAction("Index", "Home");

        var visible = Role == Workspace.Admin ? db.Results.AsNoTracking() : VisibleResults();
        var query = db.Records.AsNoTracking().Include(x => x.SportResult)
            .Where(x => visible.Any(result => result.Id == x.SportResultId));
        if (currentOnly) query = query.Where(x => x.Current);
        if (disciplineId > 0) query = query.Where(x => x.DisciplineId == disciplineId);
        return View(new RecordsPage(currentOnly,
            await query.OrderByDescending(x => x.RegisteredAt).ThenByDescending(x => x.Id).ToListAsync(),
            await Disciplines().ToListAsync(), disciplineId));
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        if (Role != Workspace.Coach || !await CanView()) return RedirectToAction("Index", "Home");
        return View(await Editor(new ResultInput()));
    }

    [HttpPost]
    public async Task<IActionResult> Create(ResultInput input)
    {
        if (Role != Workspace.Coach) return RedirectToAction("Index", "Home");

        await using var transaction = await db.BeginWriteAsync();
        var coach = await db.Coaches.SingleOrDefaultAsync(x => x.Id == PersonId && x.Active);
        if (coach is null) return RedirectToAction("Index", "Home");

        if (!TryResultValue(input.Value, out var value))
            ModelState.AddModelError(nameof(input.Value), "Введите положительное число с точностью до 6 знаков после запятой.");

        var athlete = await EligibleAthletes().SingleOrDefaultAsync(x => x.Active && x.Id == input.AthleteId);
        if (athlete is null)
            ModelState.AddModelError(nameof(input.AthleteId), "Выберите активного спортсмена своей команды.");

        var discipline = await Disciplines().SingleOrDefaultAsync(x => x.Id == input.DisciplineId && x.Active && x.Sport.Active);
        if (discipline is null)
            ModelState.AddModelError(nameof(input.DisciplineId), "Выберите активную дисциплину.");

        Team? team = null;
        if (athlete is not null && discipline is not null)
        {
            team = await db.Teams.Where(x => x.Active && x.Country.Active
                    && x.Sports.Any(sport => sport.Id == discipline.SportId)
                    && db.Coaches.Any(c => c.Id == coach.Id && c.Teams.Contains(x))
                    && db.Athletes.Any(a => a.Id == athlete.Id && a.Teams.Contains(x)))
                .OrderBy(x => x.Id).FirstOrDefaultAsync();
            if (team is null)
                ModelState.AddModelError(nameof(input.DisciplineId), "Вид спорта должен входить в программу общей команды.");
        }

        var competition = await FindCompetition(input);
        if (!ModelState.IsValid)
            return View(await Editor(input));

        var result = new SportResult
        {
            AthleteId = athlete!.Id, AthleteName = athlete.FullName,
            CoachId = coach.Id, CoachName = coach.FullName,
            TeamId = team!.Id, CountryId = team.CountryId,
            SportId = discipline!.SportId, SportName = discipline.Sport.Name,
            DisciplineId = discipline.Id, DisciplineName = discipline.Name, Unit = discipline.Unit,
            Competition = competition!, CompetitionName = competition!.Name, Venue = competition.Venue,
            Date = competition.Date, Value = value
        };
        var previous = await db.Records.Include(x => x.SportResult)
            .SingleOrDefaultAsync(x => x.DisciplineId == discipline.Id && x.Current);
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
                DisciplineId = discipline.Id, SportResult = result, RegisteredAt = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["Notice"] = isRecord ? "Результат сохранён. Зарегистрирован новый рекорд." : "Результат сохранён.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> CanView() => Role switch
    {
        Workspace.Coach => await db.Coaches.AnyAsync(x => x.Id == PersonId && x.Active),
        Workspace.Athlete => await db.Athletes.AnyAsync(x => x.Id == PersonId),
        _ => false
    };

    private IQueryable<Athlete> EligibleAthletes()
    {
        var coachId = PersonId;
        return db.Athletes.AsNoTracking().Where(athlete => athlete.Teams.Any(team =>
            team.Active && team.Country.Active && db.Coaches.Any(coach => coach.Id == coachId && coach.Teams.Contains(team))));
    }

    private IQueryable<SportResult> VisibleResults()
    {
        var results = db.Results.AsNoTracking();
        var athletes = EligibleAthletes().Select(athlete => athlete.Id);
        return Role == Workspace.Athlete
            ? results.Where(x => x.AthleteId == PersonId)
            : results.Where(x => athletes.Contains(x.AthleteId));
    }

    private IOrderedQueryable<Discipline> Disciplines() =>
        db.Disciplines.AsNoTracking().Include(x => x.Sport).OrderBy(x => x.Sport.Name).ThenBy(x => x.Name);

    private async Task<ResultEditor> Editor(ResultInput input) => new(input,
        await EligibleAthletes().Where(x => x.Active).OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ToListAsync(),
        await Disciplines().Where(x => x.Active && x.Sport.Active).ToListAsync(),
        await db.Competitions.AsNoTracking().Where(x => x.Active).OrderByDescending(x => x.Date).ThenBy(x => x.Name).ToListAsync());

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
        return competition ?? new Competition { Name = name!, Venue = venue!, Date = input.CompetitionDate!.Value };
    }

    private static bool TryResultValue(string? input, out decimal value) =>
        decimal.TryParse(input?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value)
        && value > 0 && value <= 999999999999.999999m && decimal.Round(value, 6) == value;
}
