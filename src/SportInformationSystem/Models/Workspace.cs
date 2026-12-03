namespace SportInformationSystem.Models;

public static class Workspace
{
    public const string Admin = "admin";
    public const string Coach = "coach";
    public const string Athlete = "athlete";

    public static string? Role(this ISession session) => session.GetString("Role");
    public static int PersonId(this ISession session) => session.GetInt32("PersonId") ?? 0;

    public static string Label(string? role) => role switch
    {
        Admin => "Администратор",
        Coach => "Тренер",
        Athlete => "Спортсмен",
        _ => "Выбор роли"
    };
}
