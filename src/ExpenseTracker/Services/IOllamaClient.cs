namespace ExpenseTracker.Services;

public interface IOllamaClient
{
    Task<string> GenerateAsync(
        string feature,
        string prompt,
        CancellationToken cancellationToken);
}
