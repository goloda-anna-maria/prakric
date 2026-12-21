using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Models;

/// <summary>Request payload containing the expense comment to classify.</summary>
public sealed record ExpenseCategorySuggestionRequest
{
    /// <summary>Comment used to suggest an expense category.</summary>
    [Required, StringLength(4000)]
    public required string Comment { get; init; }
}
