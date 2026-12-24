// Проверка чисел и перевод времени в секунды и обратно.
using System.Globalization;

namespace SportInformationSystem.Models;

public static class ResultValue
{
    private const decimal Maximum = 999999999999.999999m;

    // Определяет по единице измерения, нужен ли ввод времени.
    public static bool IsDuration(string unit) => unit.Trim().TrimEnd('.').ToLowerInvariant() is
        "s" or "sec" or "secs" or "second" or "seconds" or "с" or "сек" or "секунда" or "секунды" or "секунд";

    // Разбирает число и проверяет его диапазон и точность.
    public static bool TryParseNumber(string? input, out decimal value) =>
        TryDecimal(input, out value) && IsValidTotal(value);

    // Проверяет часы, минуты и секунды и вычисляет общее число секунд.
    public static bool TryParseDuration(ResultInput input, out decimal value)
    {
        value = 0;
        if (!TryWholePart(input.Hours, out var hours)
            || !TryWholePart(input.Minutes, out var minutes)
            || minutes >= 60
            || !TryDecimal(string.IsNullOrWhiteSpace(input.Seconds) ? "0" : input.Seconds, out var seconds)
            || seconds >= 60)
            return false;

        value = hours * 3600m + minutes * 60m + seconds;
        return IsValidTotal(value);
    }

    // Выводит время или число с единицей измерения.
    public static string Format(decimal value, string unit)
    {
        if (!IsDuration(unit)) return $"{value:0.######} {unit}";

        var hours = decimal.Truncate(value / 3600);
        var minutes = decimal.Truncate(value % 3600 / 60);
        var seconds = value % 60;
        return $"{hours:00}:{minutes:00}:{seconds:00.######}";
    }

    // Требует положительное значение в пределах Maximum с точностью до шести знаков после запятой.
    private static bool IsValidTotal(decimal value) =>
        value > 0 && value <= Maximum && decimal.Round(value, 6) == value;

    // Читает целое число, принимая пустое поле за ноль.
    private static bool TryWholePart(string? input, out int value)
    {
        value = 0;
        return string.IsNullOrWhiteSpace(input)
            || int.TryParse(input.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    // Разбирает число с точкой или запятой.
    private static bool TryDecimal(string? input, out decimal value) =>
        decimal.TryParse(input?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value);
}
