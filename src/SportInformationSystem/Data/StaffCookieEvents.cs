using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Models;

namespace SportInformationSystem.Data;

public sealed class StaffCookieEvents(SportDb db) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        if (principal is not null && principal.IsInRole(Workspace.Admin)
            && int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
        {
            var account = await db.StaffAccounts.AsNoTracking().SingleOrDefaultAsync(
                x => x.Id == accountId && x.CoachId == null && x.Active, context.HttpContext.RequestAborted);
            if (account is not null && principal.FindFirstValue("security_stamp") == account.SecurityStamp.ToString("N"))
                return;
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
