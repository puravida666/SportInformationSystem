using System.ComponentModel.DataAnnotations;

namespace SportInformationSystem.Models;

public sealed class ResultInput
{
    [Range(1, int.MaxValue, ErrorMessage = "Выберите спортсмена.")]
    public int AthleteId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Выберите дисциплину.")]
    public int DisciplineId { get; set; }
    public int CompetitionId { get; set; }

    [StringLength(120, ErrorMessage = "Название не должно превышать 120 символов.")]
    public string? CompetitionName { get; set; }

    public DateOnly? CompetitionDate { get; set; }

    [StringLength(160, ErrorMessage = "Место не должно превышать 160 символов.")]
    public string? Venue { get; set; }

    [Required(ErrorMessage = "Введите значение.")]
    [StringLength(24, ErrorMessage = "Слишком длинное значение.")]
    public string? Value { get; set; }
}

public sealed class ResultFilter
{
    [StringLength(120, ErrorMessage = "Имя для поиска не должно превышать 120 символов.")]
    public string? AthleteName { get; set; }

    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public int AthleteId { get; set; }
    public int SportId { get; set; }
    public int DisciplineId { get; set; }
}

public sealed record ResultsPage(ResultFilter Filter, IReadOnlyList<SportResult> Rows,
    IReadOnlyList<Athlete> Athletes, IReadOnlyList<Sport> Sports, IReadOnlyList<Discipline> Disciplines, bool IsCoach);

public sealed record ResultEditor(ResultInput Input, IReadOnlyList<Athlete> Athletes,
    IReadOnlyList<Discipline> Disciplines, IReadOnlyList<Competition> Competitions);

public sealed record RecordsPage(bool CurrentOnly, IReadOnlyList<Record> Rows,
    IReadOnlyList<Discipline> Disciplines, int DisciplineId);
