using System.Diagnostics;
using System.Text;
using ExpenseTracker.Data;
using ExpenseTracker.Models;
using Microsoft.Agents.AI;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Npgsql;

namespace ExpenseTracker.Services;

public interface IRagService
{
    Task<RagAnswerResponse> AnswerAsync(string question, CancellationToken cancellationToken);
    Task<RagReindexResponse> ReindexAsync(CancellationToken cancellationToken);
}

public sealed record RagSourceResponse(
    string Citation,
    int ExpenseId,
    string Content,
    double Similarity);

public sealed record RagAnswerResponse(
    string Answer,
    IReadOnlyList<RagSourceResponse> Sources,
    bool IsAvailable,
    string? Error);

public sealed record RagReindexResponse(
    int IndexedCount,
    bool IsAvailable,
    string? Error,
    string ConnectionString,
    string TableName,
    bool CommitExecuted,
    int StoredCount);

public sealed class RagService(
    ExpenseDbContext db,
    IExpenseVectorStore vectorStore,
    IChatClient chatClient,
    ILogger<RagService> logger) : IRagService
{
    private readonly string _systemPrompt = File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Prompts", "ai2-system.txt"));

    public async Task<RagAnswerResponse> AnswerAsync(
        string question,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<VectorSearchResult> matches;
        try
        {
            matches = await vectorStore.SearchAsync(question, 5, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (EmbeddingUnavailableException exception)
        {
            logger.LogError(exception, "Could not create an embedding for an AI-2 question.");
            return UnavailableAnswer();
        }
        catch (Exception exception) when (!ContainsPostgresException(exception))
        {
            logger.LogError(exception, "AI-2 vector search failed.");
            return UnavailableAnswer();
        }

        if (matches.Count == 0)
        {
            return new RagAnswerResponse(
                "У записах витрат немає достатньої інформації, щоб відповісти.",
                [],
                IsAvailable: true,
                Error: null);
        }

        var sources = matches
            .Select((match, index) => new RagSourceResponse(
                $"[{index + 1}]",
                match.ExpenseId,
                match.Content,
                match.Similarity))
            .ToArray();
        var context = new StringBuilder();
        foreach (var source in sources)
        {
            context.Append(source.Citation)
                .Append(' ')
                .AppendLine(source.Content);
        }

        var stopwatch = Stopwatch.StartNew();
        long? inputTokenCount = null;
        long? outputTokenCount = null;
        try
        {
            var agent = new ChatClientAgent(chatClient, instructions: _systemPrompt);
            var response = await agent.RunAsync(
                $"{PromptData.Wrap("context", context.ToString())}\n" +
                $"{PromptData.Wrap("question", question)}",
                options: new ChatClientAgentRunOptions
                {
                    ChatOptions = new ChatOptions
                    {
                        Instructions = _systemPrompt,
                        MaxOutputTokens = 500,
                        Tools = []
                    }
                },
                cancellationToken: cancellationToken);
            inputTokenCount = response.Usage?.InputTokenCount;
            outputTokenCount = response.Usage?.OutputTokenCount;
            if (string.IsNullOrWhiteSpace(response.Text))
            {
                throw new InvalidDataException("Ollama returned an empty answer.");
            }

            return new RagAnswerResponse(response.Text.Trim(), sources, true, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (!ContainsPostgresException(exception))
        {
            logger.LogError(exception, "AI-2 answer generation failed.");
            return UnavailableAnswer(sources);
        }
        finally
        {
            stopwatch.Stop();
            logger.LogInformation(
                "AI request completed. Feature={Feature} DurationMs={DurationMs} InputTokenCount={InputTokenCount} OutputTokenCount={OutputTokenCount}",
                "ai2-answer",
                stopwatch.ElapsedMilliseconds,
                inputTokenCount,
                outputTokenCount);
        }
    }

    public async Task<RagReindexResponse> ReindexAsync(CancellationToken cancellationToken)
    {
        var storedCount = 0;
        var commitExecuted = false;
        var connectionString = vectorStore.RedactedConnectionString;
        var tableName = vectorStore.TableName;
        try
        {
            var expenses = await db.Expenses
                .AsNoTracking()
                .OrderBy(expense => expense.Id)
                .ToListAsync(cancellationToken);

            storedCount = await vectorStore.ReplaceAllAsync(
                expenses
                    .Select(expense => (
                        expense.Id,
                        ExpenseVectorText.Format(expense)))
                    .ToArray(),
                cancellationToken);
            commitExecuted = true;

            return new RagReindexResponse(
                storedCount,
                true,
                null,
                connectionString,
                tableName,
                commitExecuted,
                storedCount);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "AI-2 reindexing failed. ConnectionString={ConnectionString}; Table={TableName}; CommitExecuted={CommitExecuted}.",
                connectionString,
                tableName,
                commitExecuted);
            return new RagReindexResponse(
                storedCount,
                false,
                "Не вдалося повністю переіндексувати витрати. Перевірте журнал застосунку.",
                connectionString,
                tableName,
                commitExecuted,
                storedCount);
        }
    }

    private static RagAnswerResponse UnavailableAnswer(
        IReadOnlyList<RagSourceResponse>? sources = null) =>
        new(
            string.Empty,
            sources ?? [],
            IsAvailable: false,
            Error: "AI-пошук тимчасово недоступний. Перевірте Ollama та embedding-модель.");

    private static bool ContainsPostgresException(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is NpgsqlException)
            {
                return true;
            }
        }

        return false;
    }
}
