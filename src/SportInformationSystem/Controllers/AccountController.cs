using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Data;
using SportInformationSystem.Models;

namespace SportInformationSystem.Controllers;

public sealed class AccountController(SportDb db, IPasswordHasher<StaffAccount> hasher) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Login()
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Home");

        ViewBag.CanSetUp = IsLocal && !await db.StaffAccounts.AnyAsync(x => x.CoachId == null);
        return View(new LoginInput());
    }

    [HttpPost]
    [EnableRateLimiting("staff-login")]
    public async Task<IActionResult> Login(LoginInput input)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Home");

        if (ModelState.IsValid)
        {
            var normalized = input.Login.ToUpperInvariant();
            var account = await db.StaffAccounts.AsNoTracking().Include(x => x.Coach)
                .SingleOrDefaultAsync(x => x.NormalizedLogin == normalized);

            if (account?.CanSignIn == true && hasher.VerifyHashedPassword(account, account.PasswordHash, input.Password)
                != PasswordVerificationResult.Failed)
                return await SignIn(account);

            ModelState.AddModelError("", "Проверьте логин и пароль.");
        }

        ViewBag.CanSetUp = IsLocal && !await db.StaffAccounts.AnyAsync(x => x.CoachId == null);
        return View(input);
    }

    [HttpGet]
    public async Task<IActionResult> Setup()
    {
        if (!IsLocal || await db.StaffAccounts.AnyAsync(x => x.CoachId == null)) return NotFound();
        return View(new NewAccountInput());
    }

    [HttpPost]
    public async Task<IActionResult> Setup(NewAccountInput input)
    {
        if (!IsLocal) return NotFound();

        await using var transaction = await db.BeginWriteAsync();
        if (await db.StaffAccounts.AnyAsync(x => x.CoachId == null)) return NotFound();
        if (input.Password is not { Length: >= 10 })
            ModelState.AddModelError(nameof(input.Password), "Пароль должен содержать не менее 10 символов.");
        if (!ModelState.IsValid) return View(input);

        var normalized = input.Login.ToUpperInvariant();
        if (await db.StaffAccounts.AnyAsync(x => x.NormalizedLogin == normalized))
        {
            ModelState.AddModelError(nameof(input.Login), "Этот логин уже используется.");
            return View(input);
        }

        var account = new StaffAccount { Login = input.Login, NormalizedLogin = normalized };
        account.PasswordHash = hasher.HashPassword(account, input.Password);
        db.StaffAccounts.Add(account);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return await SignIn(account);
    }

    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult Denied()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }

    private bool IsLocal =>
        (Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]" or "::1")
        && HttpContext.Connection.RemoteIpAddress is { } address
        && IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    private async Task<IActionResult> SignIn(StaffAccount account)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new(ClaimTypes.Name, account.Login),
            new(ClaimTypes.Role, account.Role),
            new("security_stamp", account.SecurityStamp.ToString("N"))
        };

        if (account.CoachId is { } coachId) claims.Add(new Claim("coach_id", coachId.ToString()));

        var scheme = CookieAuthenticationDefaults.AuthenticationScheme;
        await HttpContext.SignInAsync(scheme, new ClaimsPrincipal(new ClaimsIdentity(claims, scheme)));
        return RedirectToAction("Index", "Home");
    }
}
