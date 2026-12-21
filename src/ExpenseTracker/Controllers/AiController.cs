using System.ComponentModel.DataAnnotations;
using ExpenseTracker.Services;
using Microsoft.AspNetCore.Mvc;

namespace ExpenseTracker.Controllers;

/// <summary>Request for an answer grounded in the user's expense records.</summary>
public sealed record RagQuestionRequest
{
    /// <summary>The question to answer using indexed expense records.</summary>
    [Required, StringLength(2000)]
    public required string Question { get; init; }
}

[ApiController]
[Route("api/ai")]
public sealed class AiController(IRagService ragService) : ControllerBase
{
    /// <summary>Answers a question using semantically relevant expenses and citations.</summary>
    [HttpPost("ask")]
    [ProducesResponseType(typeof(RagAnswerResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(RagAnswerResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<RagAnswerResponse>> Ask(
        [FromBody] RagQuestionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await ragService.AnswerAsync(request.Question, cancellationToken);
        return result.IsAvailable
            ? Ok(result)
            : StatusCode(StatusCodes.Status503ServiceUnavailable, result);
    }

    /// <summary>Indexes or refreshes the pgvector representation of all expenses.</summary>
    [HttpPost("reindex")]
    [ProducesResponseType(typeof(RagReindexResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(RagReindexResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<RagReindexResponse>> Reindex(CancellationToken cancellationToken)
    {
        var result = await ragService.ReindexAsync(cancellationToken);
        return result.IsAvailable
            ? Ok(result)
            : StatusCode(StatusCodes.Status503ServiceUnavailable, result);
    }
}
