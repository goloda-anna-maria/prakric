using ExpenseTracker.Models;

namespace ExpenseTracker.Services;

public interface ICategorySuggestionService
{
    Task<string> SuggestCategoryAsync(string comment, CancellationToken cancellationToken);
}

public interface ICommentQuestionService
{
    Task<string> AnswerAsync(
        string question,
        IReadOnlyCollection<Expense> expenses,
        CancellationToken cancellationToken);
}

public interface IMonthlyAnalysisService
{
    Task<string> AnalyzeAsync(
        int year,
        int month,
        IReadOnlyCollection<Expense> expenses,
        CancellationToken cancellationToken);
}

public sealed class CategorySuggestionService(IOllamaClient ollamaClient)
    : ICategorySuggestionService
{
    public Task<string> SuggestCategoryAsync(
        string comment,
        CancellationToken cancellationToken) =>
        ollamaClient.GenerateAsync(
            "ai1-category",
            $"Визнач одну коротку категорію особистих витрат за коментарем. " +
            $"Поверни лише назву категорії.\nКоментар: {comment}",
            cancellationToken);
}

public sealed class CommentQuestionService(IOllamaClient ollamaClient)
    : ICommentQuestionService
{
    public Task<string> AnswerAsync(
        string question,
        IReadOnlyCollection<Expense> expenses,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(question.Length, 1000);
        var comments = string.Join(
            Environment.NewLine,
            expenses.Select(expense =>
                $"{expense.Date:yyyy-MM-dd} | {expense.Category} | " +
                $"{expense.Amount:0.00} | {expense.Comment}"));

        return ollamaClient.GenerateAsync(
            "expense-question",
            $"Відповідай на запитання лише на основі наведених витрат. " +
            $"Якщо даних недостатньо, скажи про це.\nЗапитання: {question}\nВитрати:\n{comments}",
            cancellationToken);
    }
}

public sealed class MonthlyAnalysisService(IOllamaClient ollamaClient)
    : IMonthlyAnalysisService
{
    public Task<string> AnalyzeAsync(
        int year,
        int month,
        IReadOnlyCollection<Expense> expenses,
        CancellationToken cancellationToken)
    {
        var totals = expenses
            .GroupBy(expense => expense.Category)
            .Select(group => $"{group.Key}: {group.Sum(expense => expense.Amount):0.00}");
        var categoryTotals = string.Join(Environment.NewLine, totals);

        return ollamaClient.GenerateAsync(
            "monthly-analysis",
            $"Коротко проаналізуй витрати за {year}-{month:00} українською. " +
            $"Не вигадуй даних; наведи суми за категоріями та загальну суму.\n{categoryTotals}",
            cancellationToken);
    }
}
