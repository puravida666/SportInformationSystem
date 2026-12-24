// Учёт выступлений и рекордов с проверкой прав сотрудников.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Data;
using SportInformationSystem.Models;

namespace SportInformationSystem.Controllers;

// Конструктор получает контекст базы для проверки состава команд, сохранения результатов и пересчёта рекордов.
public sealed class ResultsController(SportDb db) : Controller
{
    // Фильтрует выступления по спортсмену, виду спорта, дисциплине, зачёту и датам, затем определяет доступные действия.
    public async Task<IActionResult> Index(ResultFilter filter)
    {
        var results = db.Results.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.AthleteName))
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

        IReadOnlySet<int> manageableIds = User.IsInRole(Workspace.Admin)
            ? rows.Select(x => x.Id).ToHashSet()
            : User.IsInRole(Workspace.Coach)
                ? (await ManagedResults().Select(x => x.Id).ToListAsync()).ToHashSet()
                : new HashSet<int>();
        return View(new ResultsPage(filter, rows,
            await db.Sports.AsNoTracking().OrderBy(x => x.Name).ToListAsync(),
            await Disciplines().ToListAsync(), manageableIds));
    }

    // Показывает действующие рекорды или историю по дисциплине и зачёту.
    public async Task<IActionResult> Records(bool currentOnly = true, int disciplineId = 0, CompetitionCategory? category = null)
    {

        var query = db.Records.AsNoTracking().Include(x => x.SportResult).AsQueryable();
        if (currentOnly) query = query.Where(x => x.Current);
        if (disciplineId > 0) query = query.Where(x => x.DisciplineId == disciplineId);
        if (category is not null) query = query.Where(x => x.Category == category);
        return View(new RecordsPage(currentOnly,
            await query.OrderByDescending(x => x.RegisteredAt).ThenByDescending(x => x.Id).ToListAsync(),
            await Disciplines().ToListAsync(), disciplineId, category));
    }

    // Открывает форму нового результата.
    [Authorize(Roles = Workspace.Staff)]
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        return View(await Editor(new ResultInput()));
    }

    // Передаёт данные в Save без идентификатора для создания результата.
    [Authorize(Roles = Workspace.Staff)]
    [HttpPost]
    public Task<IActionResult> Create(ResultInput input) => Save(input, null);

    // Проверяет доступ и заполняет форму выбранным результатом.
    [Authorize(Roles = Workspace.Staff)]
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var result = await ManagedResults().Include(x => x.Competition).SingleOrDefaultAsync(x => x.Id == id);
        if (result is null) return NotFound();

        var input = new ResultInput
        {
            AthleteId = result.AthleteId, DisciplineId = result.DisciplineId, CompetitionId = result.CompetitionId,
            TeamId = result.TeamId, Category = result.Category, International = result.Competition.International,
            Value = result.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        if (ResultValue.IsDuration(result.Unit))
        {
            input.Hours = decimal.Truncate(result.Value / 3600).ToString("0");
            input.Minutes = decimal.Truncate(result.Value % 3600 / 60).ToString("0");
            input.Seconds = (result.Value % 60).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
        }

        return View("Create", await Editor(input, id));
    }

    // Передаёт исправленные данные и идентификатор в Save.
    [Authorize(Roles = Workspace.Staff)]
    [HttpPost]
    public Task<IActionResult> Edit(int id, ResultInput input) => Save(input, id);

    // Запрашивает подтверждение удаления доступного результата.
    [Authorize(Roles = Workspace.Staff)]
    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await ManagedResults().SingleOrDefaultAsync(x => x.Id == id);
        return result is null ? NotFound() : View(result);
    }

    // Удаляет результат и связанный рекорд, затем пересчитывает историю в той же транзакции.
    [Authorize(Roles = Workspace.Staff)]
    [HttpPost, ActionName(nameof(Delete))]
    public async Task<IActionResult> ConfirmDeletion(int id)
    {
        await using var transaction = await db.BeginWriteAsync();
        var result = await ManagedResults().Include(x => x.Record).SingleOrDefaultAsync(x => x.Id == id);
        if (result is null) return NotFound();

        if (result.Record is { } record) db.Records.Remove(record);
        db.Results.Remove(result);
        await db.SaveChangesAsync();
        await RebuildRecords(result.DisciplineId, result.Category);
        await transaction.CommitAsync();
        TempData["Notice"] = "Результат удалён.";
        return RedirectToAction(nameof(Index));
    }

    // Проверяет права, спортсмена, дисциплину, команду и значение. Сохраняет выступление и обновляет рекорды зачёта.
    private async Task<IActionResult> Save(ResultInput input, int? id)
    {
        await using var transaction = await db.BeginWriteAsync();
        var stored = id is null ? null : await ManagedResults().SingleOrDefaultAsync(x => x.Id == id);
        if (id is not null && stored is null) return NotFound();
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
            return View("Create", await Editor(input, id));

        var oldDiscipline = stored?.DisciplineId;
        var oldCategory = stored?.Category;
        var result = stored ?? new SportResult();
        result.AthleteId = athlete!.Id;
        result.AthleteName = athlete.FullName;
        result.TeamId = team!.Id;
        result.TeamName = team.Name;
        result.CountryId = team.CountryId;
        result.CountryName = team.Country.Name;
        result.SportId = discipline!.SportId;
        result.SportName = discipline.Sport.Name;
        result.DisciplineId = discipline.Id;
        result.DisciplineName = discipline.Name;
        result.Unit = discipline.Unit;
        result.Competition = competition!;
        result.CompetitionName = competition!.Name;
        result.Venue = competition.Venue;
        result.Date = competition.Date;
        result.Value = value;
        result.Category = input.Category;

        // При переносе результата пересчитываем и старый, и новый зачёт.
        if (stored is not null)
        {
            if (oldDiscipline != result.DisciplineId || oldCategory != result.Category)
                await db.Records.Where(x => x.SportResultId == result.Id).ExecuteDeleteAsync();
            await db.SaveChangesAsync();
            if (oldDiscipline != result.DisciplineId || oldCategory != result.Category)
                await RebuildRecords(oldDiscipline!.Value, oldCategory!.Value);
            await RebuildRecords(result.DisciplineId, result.Category);
            await transaction.CommitAsync();
            TempData["Notice"] = "Результат изменён.";
            return RedirectToAction(nameof(Index));
        }

        if (User.IsInRole(Workspace.Coach))
        {
            var coach = await db.Coaches.AsNoTracking().SingleAsync(x => x.Id == User.PersonId());
            result.CoachId = coach.Id;
            result.CoachName = coach.FullName;
        }
        var previous = await db.Records.Include(x => x.SportResult)
            .SingleOrDefaultAsync(x => x.DisciplineId == discipline.Id && x.Category == input.Category && x.Current);
        // Равенство сохраняет прежний рекорд. Направление сравнения задаёт дисциплина.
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

    // Сортирует дисциплины по виду спорта и названию.
    private IOrderedQueryable<Discipline> Disciplines() =>
        db.Disciplines.AsNoTracking().Include(x => x.Sport).OrderBy(x => x.Sport.Name).ThenBy(x => x.Name);

    // Выбирает активные сборные и российские клубы с учётом прав тренера.
    private IQueryable<Team> CompetitionTeams()
    {
        var teams = db.Teams.AsNoTracking().Include(x => x.Country).Include(x => x.Sports)
            .Where(x => x.Active && x.Country.Active
                && (x.National || x.Country.Code == Country.RussianCode || x.Country.Code == Country.RussianAlpha2Code));
        return User.IsInRole(Workspace.Coach) ? teams.Where(team => CoachTeams().Contains(team)) : teams;
    }

    // Находит команды активного тренера по его идентификатору из сеанса.
    private IQueryable<Team> CoachTeams()
    {
        var coachId = User.PersonId();
        return db.Teams.Where(team => db.Coaches.Any(coach => coach.Id == coachId && coach.Active
            && coach.Teams.Contains(team)));
    }

    // Возвращает администратору все результаты, тренеру — выступления активных спортсменов за общую с ним команду.
    private IQueryable<SportResult> ManagedResults()
    {
        if (User.IsInRole(Workspace.Admin)) return db.Results;
        var teams = CoachTeams();
        return db.Results.Where(result => result.Athlete.Active && teams.Contains(result.Team)
            && result.Athlete.Teams.Contains(result.Team));
    }

    // В порядке добавления находит каждое строгое улучшение и отмечает действующий рекорд.
    private async Task RebuildRecords(int disciplineId, CompetitionCategory category)
    {
        var records = db.Records.Where(x => x.DisciplineId == disciplineId && x.Category == category);
        await records.Where(x => x.Current).ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Current, false));

        var existing = await records.AsNoTracking().ToDictionaryAsync(x => x.SportResultId);
        var lowerIsBetter = await db.Disciplines.Where(x => x.Id == disciplineId)
            .Select(x => x.LowerIsBetter).SingleAsync();
        var candidates = await db.Results.AsNoTracking()
            .Where(x => x.DisciplineId == disciplineId && x.Category == category).OrderBy(x => x.Id)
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
                    DisciplineId = disciplineId, Category = category, SportResultId = candidate.Id,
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

    // Выбирает активных спортсменов, состоящих хотя бы в одной доступной команде.
    private IQueryable<Athlete> CompetitionAthletes()
    {
        var teamIds = CompetitionTeams().Select(x => x.Id);
        return db.Athletes.AsNoTracking().Where(x => x.Active && x.Teams.Any(team => teamIds.Contains(team.Id)));
    }

    // Собирает данные и списки выбора для формы результата.
    private async Task<ResultEditor> Editor(ResultInput input, int? id = null) => new(input,
        await CompetitionAthletes().Where(x => x.Category != CompetitionCategory.Unspecified).Include(x => x.Teams).OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ToListAsync(),
        await Disciplines().Where(x => x.Active && x.Sport.Active).ToListAsync(),
        await db.Competitions.AsNoTracking().Where(x => x.Active).OrderByDescending(x => x.Date).ThenBy(x => x.Name).ToListAsync(),
        await CompetitionTeams().OrderBy(x => x.Name).ToListAsync(), id);

    // Проверяет дату и уровень старта, находит соревнование или готовит новое.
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
