namespace SportInformationSystem.Models;

public enum CompetitionCategory
{
    Unspecified,
    Men,
    Women
}

public static class CompetitionCategories
{
    public static IReadOnlyList<CompetitionCategory> Classified { get; } =
        [CompetitionCategory.Men, CompetitionCategory.Women];

    public static string Label(this CompetitionCategory category) => category switch
    {
        CompetitionCategory.Men => "Мужчины",
        CompetitionCategory.Women => "Женщины",
        _ => "Без категории"
    };
}
