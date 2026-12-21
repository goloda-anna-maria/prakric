using System.Diagnostics;
using System.Text.Json;
using ExpenseTracker.Models;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace ExpenseTracker.Services;

public sealed class AiService(IChatClient chat, ILogger<AiService> logger)
{
    private readonly IChatClient _chat = chat;
    private readonly ILogger<AiService> _logger = logger;
    private readonly string _ai1Prompt = File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Prompts", "ai1-system.txt"));
    private readonly string _ai3Prompt = File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Prompts", "ai3-system.txt"));

    public async Task<ExpenseCategorySuggestionResponse> GetCategorySuggestionAsync(
        string comment,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        long? inputTokenCount = null;
        long? outputTokenCount = null;
        try
        {
            var agent = new ChatClientAgent(_chat, instructions: _ai1Prompt);
            var response = await agent.RunAsync<ExpenseCategoryResult>(
                PromptData.Wrap("user_text", comment),
                options: new ChatClientAgentRunOptions
                {
                    ChatOptions = new ChatOptions
                    {
                        Instructions = _ai1Prompt,
                        Temperature = 0.2f,
                        MaxOutputTokens = 500,
                        Tools = []
                    }
                },
                cancellationToken: cancellationToken);
            inputTokenCount = response.Usage?.InputTokenCount;
            outputTokenCount = response.Usage?.OutputTokenCount;
            var result = ValidateCategoryResult(response.Result);

            return new ExpenseCategorySuggestionResponse(
                result.Category,
                result.Reason,
                IsAvailable: true,
                Error: null);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "AI category request failed.");
            return CreateUnavailableResult(
                "AI-функція тимчасово недоступна, спробуйте пізніше.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException exception)
        {
            _logger.LogWarning(exception, "AI category request timed out.");
            return CreateUnavailableResult(
                "Час очікування відповіді AI вичерпано. Спробуйте пізніше.");
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(exception, "AI returned an invalid structured response.");
            return CreateUnavailableResult(
                "AI повернув некоректну відповідь. Спробуйте пізніше.");
        }
        catch (InvalidDataException exception)
        {
            _logger.LogWarning(exception, "AI returned an invalid expense category result.");
            return CreateUnavailableResult(
                "AI повернув некоректну категорію або пояснення. Спробуйте пізніше.");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unexpected AI category request failure.");
            return CreateUnavailableResult(
                "Не вдалося отримати AI-підказку. Перевірте доступність Ollama та моделі.");
        }
        finally
        {
            stopwatch.Stop();
            _logger.LogInformation(
                "AI request completed. Feature={Feature} DurationMs={DurationMs} InputTokenCount={InputTokenCount} OutputTokenCount={OutputTokenCount}",
                "ai1-category",
                stopwatch.ElapsedMilliseconds,
                inputTokenCount,
                outputTokenCount);
        }
    }

    public async Task<ExpenseCategoryResult> GetCategoryAsync(
        string comment,
        CancellationToken cancellationToken = default)
    {
        var suggestion = await GetCategorySuggestionAsync(comment, cancellationToken);
        return new ExpenseCategoryResult
        {
            Category = suggestion.Category,
            Reason = suggestion.Reason
        };
    }

    public async Task<string> SuggestCategoryAsync(string comment)
    {
        var result = await GetCategorySuggestionAsync(comment);
        return JsonSerializer.Serialize(result);
    }

    public async Task<string> AskAsync(
        string instructions,
        string userText,
        CancellationToken cancellationToken = default,
        IEnumerable<string>? toolResults = null)
    {
        if (userText.Length > 1000)
        {
            throw new ArgumentOutOfRangeException(nameof(userText), "Agent input must not exceed 1000 characters.");
        }

        var stopwatch = Stopwatch.StartNew();
        long? inputTokenCount = null;
        long? outputTokenCount = null;
        try
        {
            var agentInstructions = $"{instructions}\n\n{_ai3Prompt}";
            var agent = new ChatClientAgent(_chat, instructions: agentInstructions);
            var wrappedToolResults = AgentTools.WrapToolResults(toolResults ?? []);
            var wrappedRequest = PromptData.Wrap("user_request", userText);
            var agentInput = string.IsNullOrEmpty(wrappedToolResults)
                ? wrappedRequest
                : $"{wrappedRequest}\n{wrappedToolResults}";
            var response = await agent.RunAsync(
                agentInput,
                options: new ChatClientAgentRunOptions
                {
                    ChatOptions = new ChatOptions
                    {
                        Instructions = agentInstructions,
                        MaxOutputTokens = 500,
                        Tools = []
                    }
                },
                cancellationToken: cancellationToken);
            inputTokenCount = response.Usage?.InputTokenCount;
            outputTokenCount = response.Usage?.OutputTokenCount;
            return response.Text;
        }
        finally
        {
            stopwatch.Stop();
            _logger.LogInformation(
                "AI request completed. Feature={Feature} DurationMs={DurationMs} InputTokenCount={InputTokenCount} OutputTokenCount={OutputTokenCount}",
                "agent",
                stopwatch.ElapsedMilliseconds,
                inputTokenCount,
                outputTokenCount);
        }
    }

    private static ExpenseCategoryResult ValidateCategoryResult(ExpenseCategoryResult? result)
    {
        if (result is null)
        {
            throw new InvalidDataException("AI повернув порожню відповідь.");
        }

        var reason = result.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new InvalidDataException("AI повернув відповідь без пояснення.");
        }

        if (string.IsNullOrWhiteSpace(result.Category) || IndicatesInsufficientInformation(reason))
        {
            return new ExpenseCategoryResult
            {
                Category = string.Empty,
                Reason = reason
            };
        }

        if (!ExpenseCategories.TryNormalize(result.Category, out var category))
        {
            throw new InvalidDataException("AI повернув категорію поза дозволеним списком.");
        }

        return new ExpenseCategoryResult
        {
            Category = category,
            Reason = reason
        };
    }

    private static bool IndicatesInsufficientInformation(string reason) =>
        reason.Contains("недостатньо даних", StringComparison.OrdinalIgnoreCase) ||
        reason.Contains("не вказує на конкретну", StringComparison.OrdinalIgnoreCase) ||
        reason.Contains("неможливо визначити", StringComparison.OrdinalIgnoreCase);

    private static ExpenseCategorySuggestionResponse CreateUnavailableResult(string message) =>
        new(string.Empty, message, IsAvailable: false, Error: message);
}
