using System.Security.Claims;

namespace SportInformationSystem.Models;

public static class Workspace
{
    public const string Admin = "admin";
    public const string Coach = "coach";
    public const string Staff = Admin + "," + Coach;

    public static string? Role(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.Role);

    public static int PersonId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue("coach_id"), out var id) ? id : 0;

    public static string Label(string? role) => role switch
    {
        Admin => "Администратор",
        Coach => "Тренер",
        _ => "Гость"
    };
}
