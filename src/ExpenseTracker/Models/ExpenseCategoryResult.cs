using System.ComponentModel;

namespace ExpenseTracker.Models;

public sealed class ExpenseCategoryResult
{
    [Description(
        "Expense category. Use exactly one allowed value: " +
        ExpenseCategories.AllowedValuesDescription +
        ". Use an empty string only when the comment does not provide enough information.")]
    public string Category { get; set; } = string.Empty;

    [Description(
        "A short explanation in Ukrainian based only on the expense comment; this value must not be empty.")]
    public string Reason { get; set; } = string.Empty;
}
