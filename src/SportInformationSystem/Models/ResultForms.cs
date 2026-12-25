// Параметры фильтров, ввод результата и данные для отображения форм.
using System.ComponentModel.DataAnnotations;

namespace SportInformationSystem.Models;

public sealed class ResultInput
{
    [Range(1, int.MaxValue, ErrorMessage = "Выберите спортсмена.")]
    public int AthleteId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Выберите дисциплину.")]
    public int DisciplineId { get; set; }
    public int CompetitionId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Выберите команду, за которую выступал спортсмен.")]
    public int TeamId { get; set; }
    public bool International { get; set; }
    public CompetitionCategory Category { get; set; }

    [StringLength(120, ErrorMessage = "Название не должно превышать 120 символов.")]
    public string? CompetitionName { get; set; }

    public DateOnly? CompetitionDate { get; set; }

    [StringLength(160, ErrorMessage = "Место не должно превышать 160 символов.")]
    public string? Venue { get; set; }


    [StringLength(24, ErrorMessage = "Слишком длинное значение.")]
    public string? Value { get; set; }

    [StringLength(9, ErrorMessage = "Слишком большое количество часов.")]
    public string? Hours { get; set; }

    [StringLength(2, ErrorMessage = "Введите минуты от 0 до 59.")]
    public string? Minutes { get; set; }

    [StringLength(9, ErrorMessage = "Введите секунды от 0 до 59 с точностью до 6 знаков.")]
    public string? Seconds { get; set; }

    public bool HasDurationParts => !string.IsNullOrWhiteSpace(Hours)
        || !string.IsNullOrWhiteSpace(Minutes)
        || !string.IsNullOrWhiteSpace(Seconds);
}

public sealed class ResultFilter
{
    [StringLength(120, ErrorMessage = "Имя для поиска не должно превышать 120 символов.")]
    public string? AthleteName { get; set; }

    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public int SportId { get; set; }
    public CompetitionCategory? Category { get; set; }
    public int DisciplineId { get; set; }
}

public sealed record RankedResult(SportResult Result, int Place);

public sealed record ResultsPage(ResultFilter Filter, IReadOnlyList<RankedResult> Rows,
    IReadOnlyList<Sport> Sports, IReadOnlyList<Discipline> Disciplines, IReadOnlySet<int> ManageableIds);

public sealed record ResultEditor(ResultInput Input, IReadOnlyList<Athlete> Athletes,
    IReadOnlyList<Discipline> Disciplines, IReadOnlyList<Competition> Competitions,
    IReadOnlyList<Team> Teams, int? ResultId);

public sealed record RecordsPage(bool CurrentOnly, IReadOnlyList<Record> Rows,
    IReadOnlyList<Discipline> Disciplines, int DisciplineId, CompetitionCategory? Category,
    IReadOnlySet<int> ManageableIds);
