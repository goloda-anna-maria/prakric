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

    public async Task<ExpenseCategoryResult> GetCategoryAsync(string comment)
    {
        try
        {
            var agent = new ChatClientAgent(_chat, instructions: _ai1Prompt);
            var response = await agent.RunAsync<ExpenseCategoryResult>(
                comment,
                options: new ChatClientAgentRunOptions
                {
                    ChatOptions = new ChatOptions { Temperature = 0.2f }
                });

            return ValidateCategoryResult(response.Result);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "AI category request failed.");
            return CreateUnavailableResult();
        }
        catch (TaskCanceledException exception)
        {
            _logger.LogWarning(exception, "AI category request timed out.");
            return CreateUnavailableResult();
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(exception, "AI returned an invalid structured response.");
            return CreateUnavailableResult();
        }
    }

    public async Task<string> SuggestCategoryAsync(string comment)
    {
        var result = await GetCategoryAsync(comment);
        return JsonSerializer.Serialize(result);
    }

    public async Task<string> AskAsync(string instructions, string userText)
    {
        var agent = _chat.AsAIAgent(instructions: instructions);
        var response = await agent.RunAsync(userText);

        return response.Text;
    }

    private ExpenseCategoryResult ValidateCategoryResult(ExpenseCategoryResult? result)
    {
        if (result is null)
        {
            return CreateInvalidResult("AI повернув порожню відповідь. Спробуйте ще раз.");
        }

        var reason = result.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason))
        {
            return CreateInvalidResult("AI повернув відповідь без пояснення. Спробуйте ще раз.");
        }

        if (string.IsNullOrWhiteSpace(result.Category))
        {
            return new ExpenseCategoryResult
            {
                Category = string.Empty,
                Reason = reason
            };
        }

        if (!ExpenseCategories.TryNormalize(result.Category, out var category))
        {
            return CreateInvalidResult(
                "AI повернув категорію поза дозволеним списком. Спробуйте ще раз.");
        }

        return new ExpenseCategoryResult
        {
            Category = category,
            Reason = reason
        };
    }

    private static ExpenseCategoryResult CreateUnavailableResult() =>
        new()
        {
            Category = string.Empty,
            Reason = "AI-функція тимчасово недоступна, спробуйте пізніше."
        };

    private static ExpenseCategoryResult CreateInvalidResult(string reason) =>
        new()
        {
            Category = string.Empty,
            Reason = reason
        };
}
