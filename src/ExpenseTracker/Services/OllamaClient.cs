using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace ExpenseTracker.Services;

public sealed class OllamaClient(
    HttpClient httpClient,
    IOptions<OllamaOptions> options,
    ILogger<OllamaClient> logger) : IOllamaClient
{
    public async Task<string> GenerateAsync(
        string feature,
        string prompt,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        long? inputTokenCount = null;
        long? outputTokenCount = null;
        try
        {
            using var response = await httpClient.PostAsJsonAsync(
                "api/generate",
                new
                {
                    model = options.Value.Model,
                    prompt,
                    stream = false,
                    options = new { num_predict = 500 }
                },
                cancellationToken);
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<GenerateResponse>(
                cancellationToken);
            if (string.IsNullOrWhiteSpace(result?.Response))
            {
                throw new InvalidOperationException("Ollama повернув порожню відповідь.");
            }

            inputTokenCount = result.PromptEvalCount;
            outputTokenCount = result.EvalCount;
            return result.Response.Trim();
        }
        finally
        {
            stopwatch.Stop();
            logger.LogInformation(
                "AI request completed. Feature={Feature} DurationMs={DurationMs} InputTokenCount={InputTokenCount} OutputTokenCount={OutputTokenCount}",
                feature,
                stopwatch.ElapsedMilliseconds,
                inputTokenCount,
                outputTokenCount);
        }
    }

    private sealed record GenerateResponse(
        string Response,
        [property: JsonPropertyName("prompt_eval_count")] long? PromptEvalCount,
        [property: JsonPropertyName("eval_count")] long? EvalCount);
}
