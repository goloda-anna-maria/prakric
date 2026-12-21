using ExpenseTracker.Models;
using ExpenseTracker.Services;
using Microsoft.AspNetCore.Mvc;

namespace ExpenseTracker.Controllers;

[ApiController]
[Route("api/expenses")]
public sealed class ExpenseCategoryController(AiService aiService) : ControllerBase
{
    /// <summary>Suggests a category from an expense comment without saving the expense.</summary>
    [HttpPost("category-suggestion")]
    [ProducesResponseType(typeof(ExpenseCategorySuggestionResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExpenseCategorySuggestionResponse>> SuggestCategory(
        [FromBody] ExpenseCategorySuggestionRequest request,
        CancellationToken cancellationToken)
    {
        var suggestion = await aiService.GetCategorySuggestionAsync(
            request.Comment,
            cancellationToken);

        return Ok(suggestion);
    }
}
