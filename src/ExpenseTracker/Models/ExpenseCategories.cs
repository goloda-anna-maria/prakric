namespace ExpenseTracker.Models;

public static class ExpenseCategories
{
    public const string AllowedValuesDescription =
        "Продукти; Кафе та ресторани; Транспорт; Житло та комунальні послуги; " +
        "Здоров'я; Одяг та взуття; Розваги; Освіта; Зв'язок; Побутові товари; " +
        "Подорожі; Подарунки; Інше";

    private static readonly IReadOnlyList<string> Values = Array.AsReadOnly(
        AllowedValuesDescription.Split(
            ';',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    public static IReadOnlyList<string> AllowedValues => Values;

    public static bool TryNormalize(string? category, out string normalizedCategory)
    {
        var candidate = Normalize(category);
        var match = Values.FirstOrDefault(value =>
            string.Equals(Normalize(value), candidate, StringComparison.OrdinalIgnoreCase));

        normalizedCategory = match ?? string.Empty;
        return match is not null;
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var normalized = value
            .Trim()
            .Replace('\u2018', '\'')
            .Replace('\u2019', '\'');

        return string.Join(
            ' ',
            normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
