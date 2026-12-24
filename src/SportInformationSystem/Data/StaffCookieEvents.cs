// Проверка сеанса сотрудника при обработке запроса.
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Models;

namespace SportInformationSystem.Data;

// Конструктор получает контекст базы для сверки данных сеанса с текущей учётной записью сотрудника.
public sealed class StaffCookieEvents(SportDb db) : CookieAuthenticationEvents
{
    // Сверяет доступ, роль и метку сеанса с базой и завершает сеанс при расхождении.
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        var id = int.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId) ? accountId : 0;
        var account = await db.StaffAccounts.AsNoTracking().Include(x => x.Coach)
            .SingleOrDefaultAsync(x => x.Id == id, context.HttpContext.RequestAborted);
        if (principal is not null && account?.CanSignIn == true && principal.Role() == account.Role
            && principal.PersonId() == (account.CoachId ?? 0)
            && principal.FindFirstValue("security_stamp") == account.SecurityStamp.ToString("N"))
            return;

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
