using ExpenseTracker.Models;
using ExpenseTracker.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ExpenseTracker.Controllers;

[ApiController]
[EnableRateLimiting("ai")]
[Route("api/expenses")]
public sealed class ExpenseCategoryController(
    AiService aiService,
    ILogger<Program> logger) : ControllerBase
{
    /// <summary>Suggests a category from an expense comment without saving the expense.</summary>
    [HttpPost("category-suggestion")]
    [ProducesResponseType(typeof(ExpenseCategorySuggestionResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExpenseCategorySuggestionResponse>> SuggestCategory(
        [FromBody] ExpenseCategorySuggestionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var suggestion = await aiService.GetCategorySuggestionAsync(
                request.Comment,
                cancellationToken);

            return suggestion.IsAvailable
                ? Ok(suggestion)
                : StatusCode(StatusCodes.Status503ServiceUnavailable, suggestion);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "AI endpoint failed. Feature={Feature}", "ai1-category");
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
