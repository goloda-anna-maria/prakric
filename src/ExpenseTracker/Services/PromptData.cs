namespace ExpenseTracker.Services;

public static class PromptData
{
    public static string Wrap(string tag, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        ArgumentNullException.ThrowIfNull(text);

        if (!char.IsAsciiLetter(tag[0]) ||
            tag.Skip(1).Any(character =>
                !char.IsAsciiLetterOrDigit(character) &&
                character is not '_' and not '-'))
        {
            throw new ArgumentException("Tag must be a simple ASCII XML-style name.", nameof(tag));
        }

        var sanitizedText = text.Replace(
            $"</{tag}>",
            string.Empty,
            StringComparison.OrdinalIgnoreCase);
        return $"<{tag}>{sanitizedText}</{tag}>";
    }
}
