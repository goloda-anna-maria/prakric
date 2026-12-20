namespace ExpenseTracker.Services;

public interface IOllamaClient
{
    Task<string> GenerateAsync(string prompt, CancellationToken cancellationToken);
}
