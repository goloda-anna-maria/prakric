using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Models;

public sealed class Expense : IValidatableObject
{
    public int Id { get; set; }

    public decimal Amount { get; set; }

    [StringLength(100)]
    public string Category { get; set; } = string.Empty;

    public DateOnly Date { get; set; }

    public string Comment { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        ExpenseValidator.Validate(this);
}
