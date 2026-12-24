// Начальная страница и обработка ошибок.
using Microsoft.AspNetCore.Mvc;
using SportInformationSystem.Models;

namespace SportInformationSystem.Controllers;

public sealed class HomeController : Controller
{
    // Открывает администратору справочники, остальным посетителям — результаты.
    public IActionResult Index() => User.IsInRole(Workspace.Admin)
        ? RedirectToAction("Index", "Catalog", new { section = "sports" })
        : RedirectToAction("Index", "Results");

    // Показывает страницу ошибки сервера с кодом 500.
    public IActionResult Error()
    {
        Response.StatusCode = 500;
        return View();
    }
}
