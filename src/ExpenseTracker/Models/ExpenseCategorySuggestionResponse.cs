namespace ExpenseTracker.Models;

/// <summary>AI category suggestion and its availability status.</summary>
public sealed record ExpenseCategorySuggestionResponse(
    string Category,
    string Reason,
    bool IsAvailable,
    string? Error);
