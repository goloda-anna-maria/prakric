using Microsoft.Extensions.AI;

namespace ExpenseTracker.Services;

public sealed class AiService(IChatClient chat)
{
    private readonly IChatClient _chat = chat;
    private readonly string _ai1Prompt = File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Prompts", "ai1-system.txt"));

    public Task<string> SuggestCategoryAsync(string comment) =>
        AskAsync(_ai1Prompt, comment);

    public async Task<string> AskAsync(string instructions, string userText)
    {
        var agent = _chat.AsAIAgent(instructions: instructions);
        var response = await agent.RunAsync(userText);

        return response.Text;
    }
}
