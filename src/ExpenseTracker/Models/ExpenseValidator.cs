using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Models;

public static class ExpenseValidator
{
    private const decimal MaximumAmount = 9999999999.99m;

    public static IEnumerable<ValidationResult> Validate(Expense expense)
    {
        ArgumentNullException.ThrowIfNull(expense);

        if (expense.Amount <= 0m)
        {
            yield return new ValidationResult(
                "Сума має бути більшою за нуль.",
                [nameof(Expense.Amount)]);
        }
        else if (expense.Amount > MaximumAmount)
        {
            yield return new ValidationResult(
                "Сума перевищує допустиму межу.",
                [nameof(Expense.Amount)]);
        }

        if (string.IsNullOrWhiteSpace(expense.Category))
        {
            yield return new ValidationResult(
                "Категорія обов'язкова.",
                [nameof(Expense.Category)]);
        }
    }
}
