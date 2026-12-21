using Microsoft.Extensions.AI;

namespace ExpenseTracker.Services;

public sealed class AiService(IChatClient chat)
{
    private readonly IChatClient _chat = chat;

    public async Task<string> AskAsync(string instructions, string userText)
    {
        var agent = _chat.AsAIAgent(instructions: instructions);
        var response = await agent.RunAsync(userText);

        return response.Text;
    }
}
