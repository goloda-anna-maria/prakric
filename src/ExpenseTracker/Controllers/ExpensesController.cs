using ExpenseTracker.Data;
using ExpenseTracker.Models;
using ExpenseTracker.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class ExpensesController(
    ExpenseDbContext db,
    IExpenseVectorStore vectorStore) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<Expense>>> GetAll(CancellationToken ct) =>
        await db.Expenses.OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToListAsync(ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Expense>> GetById(int id, CancellationToken ct)
    {
        var item = await db.Expenses.FindAsync([id], ct);
        return item is null ? NotFound() : Ok(item);
    }

    [HttpPost]
    public async Task<ActionResult<Expense>> Create(Expense expense, CancellationToken ct)
    {
        expense.Id = 0;
        db.Expenses.Add(expense);
        await db.SaveChangesAsync(ct);
        await TryIndexExpenseAsync(expense, ct);
        return CreatedAtAction(nameof(GetById), new { id = expense.Id }, expense);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, Expense expense, CancellationToken ct)
    {
        var existing = await db.Expenses.FindAsync([id], ct);
        if (existing is null) return NotFound();

        existing.Amount = expense.Amount;
        existing.Category = expense.Category;
        existing.Date = expense.Date;
        existing.Comment = expense.Comment;

        await db.SaveChangesAsync(ct);
        await TryIndexExpenseAsync(existing, ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var existing = await db.Expenses.FindAsync([id], ct);
        if (existing is null) return NotFound();

        db.Expenses.Remove(existing);
        await db.SaveChangesAsync(ct);
        await vectorStore.DeleteAsync(id, ct);
        return NoContent();
    }

    private Task TryIndexExpenseAsync(Expense expense, CancellationToken cancellationToken) =>
        vectorStore.SaveAsync(
            expense.Id,
            ExpenseVectorText.Format(expense),
            cancellationToken);
}
