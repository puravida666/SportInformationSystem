using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Data;
using SportInformationSystem.Models;

namespace SportInformationSystem.Controllers;

[Authorize(Roles = Workspace.Admin)]
[Route("catalog/{section}")]
public sealed class CatalogController(SportDb db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string section)
    {
        var definition = CatalogSection.Find(section);
        if (definition is null) return NotFound();

        var rows = await definition.Load(db, null);
        return View(new CatalogPage(definition, rows.OrderBy(CatalogSection.Caption).ToList(),
            await LoadChoices(definition)));
    }

    [HttpGet("edit/{id:int?}")]
    public async Task<IActionResult> Edit(string section, int id)
    {
        var definition = CatalogSection.Find(section);
        if (definition is null) return NotFound();

        var row = await Find(definition, id);
        return row is null ? NotFound() : View(await Editor(definition, row));
    }

    [HttpPost("edit/{id:int?}")]
    public async Task<IActionResult> Save(string section, int id)
    {
        var definition = CatalogSection.Find(section);
        if (definition is null) return NotFound();

        await using var transaction = await db.BeginWriteAsync();
        var row = await Find(definition, id);
        if (row is null) return NotFound();

        var editor = await Editor(definition, row);
        var form = await Request.ReadFormAsync();
        var values = definition.Fields.ToDictionary(x => x.Name,
            x => editor.FixedDiscipline && x.Name != "Name"
                ? editor.Values[x.Name]
                : form[x.Name].Select(value => value?.Trim() ?? "").Distinct().ToArray());

        foreach (var field in definition.Fields)
        {
            if (editor.FixedDiscipline && field.Name != "Name") continue;
            if (!Assign(row, field, values[field.Name], editor.Options))
                ModelState.AddModelError(field.Name, $"Проверьте поле «{field.Label}».");
        }

        if (row is Country country)
        {
            country.Code = country.Code.ToUpperInvariant();
            if (!Regex.IsMatch(country.Code, "^[A-Z]{2,3}$"))
                ModelState.AddModelError("Code", "Укажите 2–3 латинские буквы.");
        }

        if (ModelState.IsValid)
            await ValidateUnique(row);
        if (!ModelState.IsValid)
            return View("Edit", editor with { Values = values });

        if (id == 0) db.Add(row);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Notice"] = "Запись сохранена.";
        return RedirectToAction(nameof(Index), new { section });
    }

    [HttpGet("delete/{id:int}")]
    public async Task<IActionResult> DeleteSport(string section, int id)
    {
        if (section != "sports") return NotFound();

        var preview = await SportDeletionPreview(id);
        return preview is null ? NotFound() : View(preview);
    }

    [HttpPost("delete/{id:int}")]
    public async Task<IActionResult> ConfirmSportDeletion(string section, int id, SportDeletionCounts confirmed)
    {
        if (section != "sports") return NotFound();

        await using var transaction = await db.BeginWriteAsync();
        var preview = await SportDeletionPreview(id);
        if (preview is null) return NotFound();
        if (!ModelState.IsValid || confirmed != preview.Counts)
        {
            ViewBag.DeletionChanged = true;
            return View("DeleteSport", preview);
        }

        // A confirmed sports catalog deletion is the only operation that removes stored result history.
        await RecordsForSport(id).ExecuteDeleteAsync();
        await ResultsForSport(id).ExecuteDeleteAsync();
        await db.Disciplines.Where(x => x.SportId == id).ExecuteDeleteAsync();
        await TeamLinksForSport(id).ExecuteDeleteAsync();
        await db.Sports.Where(x => x.Id == id).ExecuteDeleteAsync();
        await transaction.CommitAsync();

        TempData["Notice"] = $"Вид спорта «{preview.Name}» удалён.";
        return RedirectToAction(nameof(Index), new { section });
    }

    private Task<SportDeletion?> SportDeletionPreview(int id)
    {
        var results = ResultsForSport(id);
        var records = RecordsForSport(id);
        var links = TeamLinksForSport(id);
        return db.Sports.Where(x => x.Id == id)
            .Select(x => new SportDeletion(x.Id, x.Name, new SportDeletionCounts
            {
                Disciplines = db.Disciplines.Count(discipline => discipline.SportId == id),
                Results = results.Count(),
                Records = records.Count(),
                TeamLinks = links.Count()
            })).SingleOrDefaultAsync();
    }

    private IQueryable<SportResult> ResultsForSport(int id) =>
        db.Results.Where(x => x.SportId == id || x.Discipline.SportId == id);

    private IQueryable<Record> RecordsForSport(int id) =>
        db.Records.Where(x => x.Discipline.SportId == id
            || x.SportResult.SportId == id || x.SportResult.Discipline.SportId == id);

    private IQueryable<Dictionary<string, object>> TeamLinksForSport(int id) =>
        db.Set<Dictionary<string, object>>("TeamSport").Where(x => EF.Property<int>(x, "SportsId") == id);

    [HttpPost("state/{id:int}")]
    public async Task<IActionResult> ChangeState(string section, int id, string operation)
    {
        var definition = CatalogSection.Find(section);
        if (definition is null || id < 1) return NotFound();
        if (section == "sports" && operation == "delete")
            return RedirectToAction(nameof(DeleteSport), new { section, id });

        await using var transaction = await db.BeginWriteAsync();
        var row = await Find(definition, id);
        if (row is null) return NotFound();

        switch (operation)
        {
            case "activate":
                row.Active = true;
                TempData["Notice"] = "Запись активирована.";
                break;
            case "deactivate":
                row.Active = false;
                TempData["Notice"] = "Запись деактивирована.";
                break;
            case "delete":
                if (await HasDependents(row))
                {
                    TempData["Notice"] = "Запись связана с другими данными. Вы можете деактивировать её.";
                    return RedirectToAction(nameof(Index), new { section });
                }
                db.Remove(row);
                TempData["Notice"] = "Запись удалена.";
                break;
            default:
                return BadRequest();
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return RedirectToAction(nameof(Index), new { section });
    }

    private async Task<CatalogItem?> Find(CatalogSection section, int id) =>
        id == 0 ? section.Create() : (await section.Load(db, id)).SingleOrDefault();

    private async Task<CatalogEditor> Editor(CatalogSection section, CatalogItem row) =>
        new(section, row.Id, row.Active, section.Fields.ToDictionary(x => x.Name, x => x.Values(row)),
            await LoadChoices(section, row), row is Discipline && await UsedInResult(row));

    private async Task<Dictionary<string, List<CatalogItem>>> LoadChoices(CatalogSection section, CatalogItem? row = null)
    {
        var choices = new Dictionary<string, List<CatalogItem>>();
        foreach (var field in section.Fields.Where(x => x.Source is not null))
        {
            var selected = row is null ? [] : field.Values(row);
            var options = await CatalogSection.Find(field.Source)!.Load(db, null);
            choices[field.Name] = options
                .Where(x => row is null || x.Active || selected.Contains(x.Id.ToString(CultureInfo.InvariantCulture)))
                .OrderBy(CatalogSection.Caption).ToList();
        }
        return choices;
    }

    private bool Assign(CatalogItem row, CatalogField field, string[] values,
        IReadOnlyDictionary<string, List<CatalogItem>> choices)
    {
        var property = field.Property(row);
        var value = values.FirstOrDefault() ?? "";
        switch (field.Kind)
        {
            case "text":
                if (value.Length > field.Limit || (field.Required && value.Length == 0)) return false;
                property.SetValue(row, value.Length == 0 ? null : value);
                return true;
            case "date":
                if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date) ||
                    date.Year < 1800 || (row is Person && date > DateOnly.FromDateTime(DateTime.Today))) return false;
                property.SetValue(row, date);
                return true;
            case "flag":
                if (!bool.TryParse(value, out var direction)) return false;
                property.SetValue(row, direction);
                return true;
            case "select":
                if (!int.TryParse(value, out var id) || !choices[field.Name].Any(x => x.Id == id)) return false;
                property.SetValue(row, id);
                return true;
            case "multi":
                var allowed = choices[field.Name].ToDictionary(x => x.Id.ToString(CultureInfo.InvariantCulture));
                if (values.Length == 0 || values.Any(x => !allowed.ContainsKey(x))) return false;
                var list = (IList)property.GetValue(row)!;
                foreach (CatalogItem member in list.Cast<CatalogItem>().ToArray())
                    if (!values.Contains(member.Id.ToString(CultureInfo.InvariantCulture))) list.Remove(member);
                foreach (var selected in values.Select(x => allowed[x]))
                {
                    if (list.Cast<CatalogItem>().Any(x => x.Id == selected.Id)) continue;
                    var tracked = db.Find(selected.GetType(), selected.Id)!;
                    list.Add(tracked);
                }
                return true;
            default:
                return false;
        }
    }

    private async Task ValidateUnique(CatalogItem row)
    {
        var duplicate = row switch
        {
            Sport item => await db.Sports.AnyAsync(x => x.Id != item.Id && x.Name == item.Name),
            Discipline item => await db.Disciplines.AnyAsync(x => x.Id != item.Id && x.SportId == item.SportId && x.Name == item.Name),
            Team item => await db.Teams.AnyAsync(x => x.Id != item.Id && x.CountryId == item.CountryId && x.Name == item.Name),
            Country item => await db.Countries.AnyAsync(x => x.Id != item.Id && x.Name == item.Name),
            Competition item => await db.Competitions.AnyAsync(x =>
                x.Id != item.Id && x.Name == item.Name && x.Date == item.Date && x.Venue == item.Venue),
            _ => false
        };
        if (duplicate) ModelState.AddModelError("Name", "Такая запись уже существует.");
        if (row is Country country && await db.Countries.AnyAsync(x => x.Id != country.Id && x.Code == country.Code))
            ModelState.AddModelError("Code", "Этот код уже используется.");
    }

    private Task<bool> UsedInResult(CatalogItem row) => row switch
    {
        Country => db.Results.AnyAsync(x => x.CountryId == row.Id),
        Team => db.Results.AnyAsync(x => x.TeamId == row.Id),
        Discipline => db.Results.AnyAsync(x => x.DisciplineId == row.Id),
        Athlete => db.Results.AnyAsync(x => x.AthleteId == row.Id),
        Coach => db.Results.AnyAsync(x => x.CoachId == row.Id),
        Competition => db.Results.AnyAsync(x => x.CompetitionId == row.Id),
        _ => Task.FromResult(false)
    };

    private async Task<bool> HasDependents(CatalogItem row)
    {
        if (await UsedInResult(row)) return true;

        return row switch
        {
            Coach => await db.StaffAccounts.AnyAsync(x => x.CoachId == row.Id),
            Country => await db.Teams.AnyAsync(x => x.CountryId == row.Id),
            Team => await db.Athletes.AnyAsync(x => x.Teams.Any(team => team.Id == row.Id))
                || await db.Coaches.AnyAsync(x => x.Teams.Any(team => team.Id == row.Id)),
            _ => false
        };
    }
}
