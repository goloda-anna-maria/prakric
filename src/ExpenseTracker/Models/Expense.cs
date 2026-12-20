namespace ExpenseTracker.Models;

public sealed class Expense
{
    public int Id { get; set; }

    public decimal Amount { get; set; }

    public string Category { get; set; } = string.Empty;

    public DateOnly Date { get; set; }

    public string Comment { get; set; } = string.Empty;
}
