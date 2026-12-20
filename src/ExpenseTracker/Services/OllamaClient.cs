using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace ExpenseTracker.Services;

public sealed class OllamaClient(
    HttpClient httpClient,
    IOptions<OllamaOptions> options) : IOllamaClient
{
    public async Task<string> GenerateAsync(
        string prompt,
        CancellationToken cancellationToken)
    {
        using var response = await httpClient.PostAsJsonAsync(
            "api/generate",
            new
            {
                model = options.Value.Model,
                prompt,
                stream = false
            },
            cancellationToken);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<GenerateResponse>(
            cancellationToken);
        if (string.IsNullOrWhiteSpace(result?.Response))
        {
            throw new InvalidOperationException("Ollama повернув порожню відповідь.");
        }

        return result.Response.Trim();
    }

    private sealed record GenerateResponse(string Response);
}
