namespace ExpenseTracker.Services;

public static class AgentTools
{
    public static string WrapToolResult(string result) =>
        PromptData.Wrap("tool_result", result);

    public static string WrapToolResults(IEnumerable<string> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        return string.Join(Environment.NewLine, results.Select(WrapToolResult));
    }
}
