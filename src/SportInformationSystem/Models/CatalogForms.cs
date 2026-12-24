// Правила построения общих форм справочников.
using System.Collections;
using System.Globalization;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using SportInformationSystem.Data;

namespace SportInformationSystem.Models;

public sealed record CatalogField(string Name, string Label, string Kind, int Limit = 0, bool Required = true, string? Source = null,
    string? TrueLabel = null, string? FalseLabel = null)
{
    // Находит свойство объекта по имени поля.
    public PropertyInfo Property(CatalogItem item) => item.GetType().GetProperty(Name)!;

    // Преобразует значение свойства в строки формы.
    public string[] Values(CatalogItem item) => Property(item).GetValue(item) switch
    {
        DateOnly date when date != default => [date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)],
        DateOnly => [],
        int id when id > 0 => [id.ToString(CultureInfo.InvariantCulture)],
        int => [],
        bool value => [value ? "true" : "false"],
        CompetitionCategory category => [category.ToString()],
        IList items => items.Cast<CatalogItem>().Select(x => x.Id.ToString(CultureInfo.InvariantCulture)).ToArray(),
        string value => [value],
        _ => []
    };
}

public sealed record CatalogSection(string Key, string Title, CatalogField[] Fields,
    Func<CatalogItem> Create, Func<SportDb, int?, Task<List<CatalogItem>>> Load)
{
    public static readonly CatalogSection[] All =
    [
        Define<Sport>("sports", "Виды спорта", [Text("Name", "Название", 120)]),
        Define<Discipline>("disciplines", "Дисциплины",
        [
            Text("Name", "Название", 120), Link("SportId", "Вид спорта", "sports"),
            Text("Unit", "Единица измерения", 24), Flag("LowerIsBetter", "Тип результата", "Меньше — лучше", "Больше — лучше")
        ]),
        Define<Country>("countries", "Страны", [Text("Name", "Название", 120), Text("Code", "Код страны (2–3 буквы)", 3)]),
        Define<Team>("teams", "Команды",
        [
            Text("Name", "Название", 120), Link("CountryId", "Страна", "countries"),
            Flag("National", "Тип команды", "Сборная", "Клуб"),
            new("Sports", "Виды спорта", "multi", Source: "sports")
        ], "Sports"),
        Define<Athlete>("athletes", "Спортсмены",
            [.. PersonFields("Rank", "Звание"), new("Category", "Категория", "category")], "Teams"),
        Define<Coach>("coaches", "Тренеры", PersonFields("Qualification", "Квалификация"), "Teams"),
        Define<Competition>("competitions", "Соревнования",
        [Text("Name", "Название", 120), new("Date", "Дата проведения", "date"), Text("Venue", "Место проведения", 160),
            Flag("International", "Уровень", "Международное", "Внутреннее")])
    ];

    // Находит описание раздела по ключу из адреса страницы.
    public static CatalogSection? Find(string? key) => All.FirstOrDefault(x => x.Key == key);

    // Формирует подпись записи для списка выбора.
    public static string Caption(CatalogItem item) => item switch
    {
        Person person => person.FullName,
        Team team => $"{team.Name} ({(team.National ? "сборная" : "клуб")})",
        Competition competition => $"{competition.Name} · {competition.Date:dd.MM.yyyy} · {competition.Venue}",
        NamedItem named => named.Name,
        _ => ""
    };

    // Описывает общие и специальные поля спортсмена и тренера.
    private static CatalogField[] PersonFields(string field, string label) =>
    [
        Text("LastName", "Фамилия", 80), Text("FirstName", "Имя", 80), Text("MiddleName", "Отчество", 80, false),
        new("BirthDate", "Дата рождения", "date"), Text(field, label, 120),
        new("Teams", "Команды", "multi", Source: "teams")
    ];

    // Задаёт длину и обязательность текстового поля.
    private static CatalogField Text(string name, string label, int limit, bool required = true) =>
        new(name, label, "text", limit, required);

    // Описывает выбор из двух логических значений.
    private static CatalogField Flag(string name, string label, string trueLabel, string falseLabel) =>
        new(name, label, "flag", TrueLabel: trueLabel, FalseLabel: falseLabel);

    // Связывает поле со списком записей другого справочника.
    private static CatalogField Link(string name, string label, string source) =>
        new(name, label, "select", Source: source);

    // Задаёт способ создания и загрузки сущностей раздела и их связей.
    private static CatalogSection Define<T>(string key, string title, CatalogField[] fields, params string[] includes)
        where T : CatalogItem, new() =>
        new(key, title, fields, () => new T(), async (db, id) =>
        {
            IQueryable<T> query = db.Set<T>();
            foreach (var include in includes)
                query = query.Include(include);

            query = id.HasValue ? query.Where(x => x.Id == id.Value) : query.AsNoTracking();
            return (await query.ToListAsync()).Cast<CatalogItem>().ToList();
        });
}

public sealed record CatalogPage(CatalogSection Section, IReadOnlyList<CatalogItem> Rows,
    IReadOnlyDictionary<string, List<CatalogItem>> Options);

public sealed record CatalogEditor(CatalogSection Section, int Id, bool Active,
    IReadOnlyDictionary<string, string[]> Values, IReadOnlyDictionary<string, List<CatalogItem>> Options,
    bool FixedDiscipline);
