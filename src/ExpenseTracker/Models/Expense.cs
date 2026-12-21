using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Models;

public sealed class Expense
{
    public int Id { get; set; }

    [Range(typeof(decimal), "0.01", "9999999999.99",
        ErrorMessage = "Сума має бути більшою за нуль.")]
    public decimal Amount { get; set; }

    [Required(ErrorMessage = "Категорія обов'язкова.")]
    [StringLength(100)]
    public string Category { get; set; } = string.Empty;

    public DateOnly Date { get; set; }

    public string Comment { get; set; } = string.Empty;
}
