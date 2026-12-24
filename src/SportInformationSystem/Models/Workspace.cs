// Названия ролей и данные вошедшего сотрудника.
using System.Security.Claims;

namespace SportInformationSystem.Models;

public static class Workspace
{
    public const string Admin = "admin";
    public const string Coach = "coach";
    public const string Staff = Admin + "," + Coach;

    // Извлекает роль из данных сеанса.
    public static string? Role(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.Role);

    // Возвращает идентификатор тренера или ноль при отсутствии привязки.
    public static int PersonId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue("coach_id"), out var id) ? id : 0;

    // Переводит код роли в подпись для меню.
    public static string Label(string? role) => role switch
    {
        Admin => "Администратор",
        Coach => "Тренер",
        _ => "Гость"
    };
}
