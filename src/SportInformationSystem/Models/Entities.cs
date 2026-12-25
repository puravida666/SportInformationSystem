// Сущности спортивного учёта и связи между ними в базе данных.
using System.ComponentModel.DataAnnotations;

namespace SportInformationSystem.Models;

public abstract class CatalogItem
{
    public int Id { get; set; }
    public bool Active { get; set; } = true;
}

public abstract class NamedItem : CatalogItem
{
    [MaxLength(120)]
    public string Name { get; set; } = "";
}

public sealed class Country : NamedItem
{
    public const string RussianCode = "RUS";
    public const string RussianAlpha2Code = "RU";

    public bool IsRussia => Code is RussianCode or RussianAlpha2Code;

    [MaxLength(3)]
    public string Code { get; set; } = "";
}

public sealed class Team : NamedItem
{
    public bool National { get; set; }
    public int CountryId { get; set; }
    public Country Country { get; set; } = null!;
    public List<Sport> Sports { get; } = [];
}

public sealed class Sport : NamedItem
{
    public List<Discipline> Disciplines { get; } = [];
}

public sealed class Discipline : NamedItem
{
    public int SportId { get; set; }
    public Sport Sport { get; set; } = null!;

    [MaxLength(24)]
    public string Unit { get; set; } = "";
    public bool LowerIsBetter { get; set; }
}

public abstract class Person : CatalogItem
{
    [MaxLength(80)]
    public string LastName { get; set; } = "";

    [MaxLength(80)]
    public string FirstName { get; set; } = "";

    [MaxLength(80)]
    public string? MiddleName { get; set; }

    public DateOnly BirthDate { get; set; }
    public List<Team> Teams { get; } = [];
    public string FullName => string.Join(" ", new[] { LastName, FirstName, MiddleName }.Where(part => !string.IsNullOrEmpty(part)));
}

public sealed class Athlete : Person
{
    public CompetitionCategory Category { get; set; }

    [MaxLength(120)]
    public string Rank { get; set; } = "";
}

public sealed class Coach : Person
{
    [MaxLength(120)]
    public string Qualification { get; set; } = "";
}

public sealed class Competition : NamedItem
{
    public bool International { get; set; }
    public DateOnly Date { get; set; }

    [MaxLength(160)]
    public string Venue { get; set; } = "";
}

public sealed class SportResult
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public int? CoachId { get; set; }
    public Coach? Coach { get; set; }
    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public int CountryId { get; set; }
    public Country Country { get; set; } = null!;
    public int SportId { get; set; }
    public Sport Sport { get; set; } = null!;
    public int DisciplineId { get; set; }
    public Discipline Discipline { get; set; } = null!;
    public int CompetitionId { get; set; }
    public Competition Competition { get; set; } = null!;
    public Record? Record { get; set; }
    public CompetitionCategory Category { get; set; }
    public decimal Value { get; set; }
    public DateOnly Date { get; set; }

    [MaxLength(242)]
    public string AthleteName { get; set; } = "";

    [MaxLength(242)]
    public string CoachName { get; set; } = "";

    [MaxLength(120)]
    public string TeamName { get; set; } = "";

    [MaxLength(120)]
    public string CountryName { get; set; } = "";

    [MaxLength(120)]
    public string SportName { get; set; } = "";

    [MaxLength(120)]
    public string DisciplineName { get; set; } = "";

    [MaxLength(24)]
    public string Unit { get; set; } = "";

    [MaxLength(120)]
    public string CompetitionName { get; set; } = "";

    [MaxLength(160)]
    public string Venue { get; set; } = "";

    // Статус выступления зависит от наличия и актуальности связанного рекорда.
    public string Status => Record switch
    {
        { Current: true } => "Рекордный",
        { Current: false } => "Рекорд побит",
        _ => "Зачтён"
    };
}

public sealed class Record
{
    public int CompetitionId { get; set; }
    public int Id { get; set; }
    public int DisciplineId { get; set; }
    public Discipline Discipline { get; set; } = null!;
    public int SportResultId { get; set; }
    public SportResult SportResult { get; set; } = null!;
    public CompetitionCategory Category { get; set; }
    public bool Current { get; set; } = true;
    public DateTimeOffset RegisteredAt { get; set; }
    public decimal Value => SportResult.Value;
    public DateOnly Date => SportResult.Date;
}
