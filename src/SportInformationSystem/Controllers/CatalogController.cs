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
            if (id == 0 && !country.IsRussia)
                ModelState.AddModelError("Code", "Для новых записей доступна только Россия. Укажите RUS или RU.");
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
    public async Task<IActionResult> Delete(string section, int id)
    {
        var definition = CatalogSection.Find(section);
        if (definition is null || id < 1) return NotFound();

        var row = await Find(definition, id);
        if (row is null) return NotFound();

        return View(await new CatalogRemoval(db, row).PreviewAsync(definition));
    }

    [HttpPost("delete/{id:int}")]
    public async Task<IActionResult> ConfirmDeletion(string section, int id, CatalogDeletionCounts confirmed)
    {
        var definition = CatalogSection.Find(section);
        if (definition is null || id < 1) return NotFound();

        await using var transaction = await db.BeginWriteAsync();
        var row = await Find(definition, id);
        if (row is null) return NotFound();

        var removal = new CatalogRemoval(db, row);
        var preview = await removal.PreviewAsync(definition);
        if (!ModelState.IsValid || confirmed != preview.Counts)
        {
            ViewBag.DeletionChanged = true;
            return View("Delete", preview);
        }

        await removal.DeleteAsync(preview.Counts);
        await transaction.CommitAsync();
        TempData["Notice"] = $"Запись «{preview.Name}» удалена.";
        return RedirectToAction(nameof(Index), new { section });
    }

    [HttpPost("state/{id:int}")]
    public async Task<IActionResult> ChangeState(string section, int id, string operation)
    {
        var definition = CatalogSection.Find(section);
        if (definition is null || id < 1) return NotFound();
        if (operation == "delete")
            return RedirectToAction(nameof(Delete), new { section, id });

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
            await LoadChoices(section, row), row is Discipline && await db.Results.AnyAsync(x => x.DisciplineId == row.Id));

    private async Task<Dictionary<string, List<CatalogItem>>> LoadChoices(CatalogSection section, CatalogItem? row = null)
    {
        var choices = new Dictionary<string, List<CatalogItem>>();
        foreach (var field in section.Fields.Where(x => x.Source is not null))
        {
            var selected = row is null ? [] : field.Values(row);
            var options = await CatalogSection.Find(field.Source)!.Load(db, null);
            if (row is Team && field.Name == "CountryId")
                options = options.Where(x => x is Country { IsRussia: true }
                    || selected.Contains(x.Id.ToString(CultureInfo.InvariantCulture))).ToList();

            if (row is Person && field.Name == "Teams")
            {
                var russianTeams = await db.Teams.Where(x => x.Country.Active
                    && (x.Country.Code == Country.RussianCode || x.Country.Code == Country.RussianAlpha2Code))
                    .Select(x => x.Id).ToListAsync();
                options = options.Where(x => russianTeams.Contains(x.Id)
                    || selected.Contains(x.Id.ToString(CultureInfo.InvariantCulture))).ToList();
            }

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
        if (row is Country country && await db.Countries.AnyAsync(x => x.Id != country.Id &&
            (x.Code == country.Code || (country.IsRussia &&
                (x.Code == Country.RussianCode || x.Code == Country.RussianAlpha2Code)))))
            ModelState.AddModelError("Code", "Этот код страны уже используется.");
    }
}
