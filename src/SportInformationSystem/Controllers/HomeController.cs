using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Data;
using SportInformationSystem.Models;

namespace SportInformationSystem.Controllers;

public sealed class HomeController(SportDb db) : Controller
{
    public async Task<IActionResult> Index()
    {
        ViewBag.Coaches = await db.Coaches.AsNoTracking().Where(x => x.Active)
            .OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ToListAsync();
        ViewBag.Athletes = await db.Athletes.AsNoTracking().OrderBy(x => x.LastName)
            .ThenBy(x => x.FirstName).ToListAsync();
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> Select(string role, int personId)
    {
        var valid = role switch
        {
            Workspace.Admin => true,
            Workspace.Coach => await db.Coaches.AnyAsync(x => x.Id == personId && x.Active),
            Workspace.Athlete => await db.Athletes.AnyAsync(x => x.Id == personId),
            _ => false
        };
        if (!valid)
        {
            TempData["Notice"] = "Выберите человека из списка.";
            return RedirectToAction(nameof(Index));
        }

        HttpContext.Session.SetString("Role", role);
        HttpContext.Session.SetInt32("PersonId", role == Workspace.Admin ? 0 : personId);
        return role == Workspace.Admin
            ? RedirectToAction("Index", "Catalog", new { section = "sports" })
            : RedirectToAction("Index", "Results");
    }

    public IActionResult Error()
    {
        Response.StatusCode = 500;
        return View();
    }
}
