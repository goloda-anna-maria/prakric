using Microsoft.Extensions.AI;
using OllamaSharp;
using Pgvector;

namespace ExpenseTracker.Services;

public sealed class EmbeddingService
{
    private readonly IEmbeddingGenerator<string, Embedding<float>> _generator;

    public EmbeddingService(IHttpClientFactory httpClientFactory, string model)
    {
        _generator = new OllamaApiClient(
            httpClientFactory.CreateClient("ollama"),
            model);
    }

    public async Task<Vector> GenerateAsync(string text, CancellationToken cancellationToken)
    {
        try
        {
            var embeddings = await _generator.GenerateAsync(
                [text],
                cancellationToken: cancellationToken);

            if (embeddings.Count != 1 ||
                embeddings[0].Vector.Length != 768)
            {
                throw new InvalidDataException(
                    "The embedding model must return exactly one 768-dimension vector.");
            }

            return new Vector(embeddings[0].Vector.ToArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new EmbeddingUnavailableException(
                "The Ollama embedding model is unavailable or returned invalid data.",
                exception);
        }
    }
}

public sealed class EmbeddingUnavailableException(string message, Exception innerException)
    : Exception(message, innerException);
