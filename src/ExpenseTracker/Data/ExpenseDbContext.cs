using ExpenseTracker.Models;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Data;

public sealed class ExpenseDbContext(DbContextOptions<ExpenseDbContext> options)
    : DbContext(options)
{
    public DbSet<Expense> Expenses => Set<Expense>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("vector");
        modelBuilder.Entity<Expense>(entity =>
        {
            entity.HasKey(expense => expense.Id);
            entity.Property(expense => expense.Amount).HasPrecision(12, 2);
            entity.Property(expense => expense.Category).HasMaxLength(100).IsRequired();
            entity.Property(expense => expense.Comment).HasMaxLength(2000).IsRequired();
        });
    }
}
