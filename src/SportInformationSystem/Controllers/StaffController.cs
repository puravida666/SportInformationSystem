// Управление учётными записями тренеров для администратора.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Data;
using SportInformationSystem.Models;

namespace SportInformationSystem.Controllers;

// Конструктор получает контекст базы для управления доступом тренеров и сервис для хеширования их паролей.
[Authorize(Roles = Workspace.Admin)]
public sealed class StaffController(SportDb db, IPasswordHasher<StaffAccount> hasher) : Controller
{
    // Выводит учётные записи тренеров и состояние доступа.
    public async Task<IActionResult> Index() => View(await db.StaffAccounts.AsNoTracking()
        .Where(x => x.CoachId != null).Include(x => x.Coach).OrderBy(x => x.Login).ToListAsync());

    // Готовит форму выбора тренера.
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await LoadCoaches();
        return View(new CoachAccountInput());
    }

    // Проверяет логин и привязку к тренеру, затем создаёт учётную запись.
    [HttpPost]
    public async Task<IActionResult> Create(CoachAccountInput input)
    {
        await using var transaction = await db.BeginWriteAsync();
        if (input.Password is not { Length: >= 10 })
            ModelState.AddModelError(nameof(input.Password), "Пароль должен содержать не менее 10 символов.");

        var normalized = input.Login?.ToUpperInvariant() ?? "";
        if (await db.StaffAccounts.AnyAsync(x => x.NormalizedLogin == normalized))
            ModelState.AddModelError(nameof(input.Login), "Этот логин уже используется.");
        if (!await db.Coaches.AnyAsync(x => x.Id == input.CoachId && x.Active)
            || await db.StaffAccounts.AnyAsync(x => x.CoachId == input.CoachId))
            ModelState.AddModelError(nameof(input.CoachId), "Выберите активного тренера без учётной записи.");

        if (!ModelState.IsValid)
        {
            await LoadCoaches();
            return View(input);
        }

        var account = new StaffAccount { Login = input.Login!, NormalizedLogin = normalized, CoachId = input.CoachId };
        account.PasswordHash = hasher.HashPassword(account, input.Password);
        db.StaffAccounts.Add(account);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Notice"] = "Учётная запись тренера создана.";
        return RedirectToAction(nameof(Index));
    }

    // Загружает учётную запись для смены пароля.
    [HttpGet]
    public async Task<IActionResult> Password(int id)
    {
        var account = await CoachAccount(id);
        if (account is null) return NotFound();

        ViewBag.Login = account.Login;
        return View(new CoachPasswordInput());
    }

    // Сохраняет хеш нового пароля и обновляет метку сеанса.
    [HttpPost]
    public async Task<IActionResult> Password(int id, CoachPasswordInput input)
    {
        await using var transaction = await db.BeginWriteAsync();
        var account = await CoachAccount(id);
        if (account is null) return NotFound();

        if (!ModelState.IsValid)
        {
            ViewBag.Login = account.Login;
            return View(input);
        }

        account.PasswordHash = hasher.HashPassword(account, input.Password);
        account.SecurityStamp = Guid.NewGuid();
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Notice"] = "Пароль обновлён. Тренеру потребуется войти снова.";
        return RedirectToAction(nameof(Index));
    }

    // Разрешает или блокирует вход тренера.
    [HttpPost]
    public async Task<IActionResult> SetAccess(int id, bool enabled)
    {
        await using var transaction = await db.BeginWriteAsync();
        var account = await CoachAccount(id);
        if (account is null) return NotFound();

        if (account.Active != enabled)
        {
            account.Active = enabled;
            account.SecurityStamp = Guid.NewGuid();
            await db.SaveChangesAsync();
        }
        await transaction.CommitAsync();
        return RedirectToAction(nameof(Index));
    }

    // Ищет по идентификатору только учётную запись тренера.
    private Task<StaffAccount?> CoachAccount(int id) =>
        db.StaffAccounts.SingleOrDefaultAsync(x => x.Id == id && x.CoachId != null);

    // Выбирает активных тренеров, у которых ещё нет учётной записи.
    private async Task LoadCoaches() => ViewBag.Coaches = await db.Coaches.AsNoTracking()
        .Where(x => x.Active && !db.StaffAccounts.Any(account => account.CoachId == x.Id))
        .OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ToListAsync();
}
