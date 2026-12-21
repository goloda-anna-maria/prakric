using ExpenseTracker.Models;

namespace ExpenseTracker.Tests;

public sealed class ExpenseCategoryTests
{
    [Theory]
    [InlineData("  продукти  ", "Продукти")]
    [InlineData("Здоров’я", "Здоров'я")]
    public void TryNormalize_AllowedCategory_ReturnsCanonicalValue(
        string value,
        string expected)
    {
        var success = ExpenseCategories.TryNormalize(value, out var normalized);

        Assert.True(success);
        Assert.Equal(expected, normalized);
    }

    [Fact]
    public void TryNormalize_UnknownCategory_ReturnsFalse()
    {
        var success = ExpenseCategories.TryNormalize("Невідома категорія", out var normalized);

        Assert.False(success);
        Assert.Equal(string.Empty, normalized);
    }
}
