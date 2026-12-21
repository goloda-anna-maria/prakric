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

    public async Task<ExpenseCategorySuggestionResponse> GetCategorySuggestionAsync(
        string comment,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var agent = new ChatClientAgent(_chat, instructions: _ai1Prompt);
            var response = await agent.RunAsync<ExpenseCategoryResult>(
                comment,
                options: new ChatClientAgentRunOptions
                {
                    ChatOptions = new ChatOptions { Temperature = 0.2f }
                },
                cancellationToken: cancellationToken);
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

    public async Task<string> AskAsync(string instructions, string userText)
    {
        var agent = _chat.AsAIAgent(instructions: instructions);
        var response = await agent.RunAsync(userText);

        return response.Text;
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
