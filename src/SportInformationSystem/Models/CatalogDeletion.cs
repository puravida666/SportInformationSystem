// Данные записи и число зависимостей для подтверждения удаления.
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace SportInformationSystem.Models;

public sealed record CatalogDeletion(CatalogSection Section, int Id, string Name, CatalogDeletionCounts Counts);

public sealed record CatalogDeletionCounts
{
    [BindRequired] public int Teams { get; set; }
    [BindRequired] public int Disciplines { get; set; }
    [BindRequired] public int Results { get; set; }
    [BindRequired] public int Records { get; set; }
    [BindRequired] public int TeamSports { get; set; }
    [BindRequired] public int AthleteTeams { get; set; }
    [BindRequired] public int CoachTeams { get; set; }
    [BindRequired] public int Accounts { get; set; }

    public (string Field, string Label, int Count)[] Rows =>
    [
        (nameof(Teams), "Команды", Teams),
        (nameof(Disciplines), "Дисциплины", Disciplines),
        (nameof(Results), "Результаты", Results),
        (nameof(Records), "Рекорды", Records),
        (nameof(TeamSports), "Привязки видов спорта к командам", TeamSports),
        (nameof(AthleteTeams), "Привязки спортсменов к командам", AthleteTeams),
        (nameof(CoachTeams), "Привязки тренеров к командам", CoachTeams),
        (nameof(Accounts), "Учётные записи тренеров", Accounts)
    ];
}
