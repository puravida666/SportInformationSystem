using Microsoft.AspNetCore.Mvc;
using SportInformationSystem.Models;

namespace SportInformationSystem.Controllers;

public sealed class HomeController : Controller
{
    public IActionResult Index() => User.IsInRole(Workspace.Admin)
        ? RedirectToAction("Index", "Catalog", new { section = "sports" })
        : RedirectToAction("Index", "Results");

    public IActionResult Error()
    {
        Response.StatusCode = 500;
        return View();
    }
}
