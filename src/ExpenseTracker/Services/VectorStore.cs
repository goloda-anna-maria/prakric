using Npgsql;
using Pgvector;

namespace ExpenseTracker.Services;

public interface IExpenseVectorStore
{
    string RedactedConnectionString { get; }
    string TableName { get; }
    Task ClearAsync(CancellationToken cancellationToken);
    Task<int> ReplaceAllAsync(
        IReadOnlyList<(int ExpenseId, string Content)> expenses,
        CancellationToken cancellationToken);
    Task SaveAsync(int expenseId, string content, CancellationToken cancellationToken);
    Task DeleteAsync(int expenseId, CancellationToken cancellationToken);
    Task<IReadOnlyList<VectorSearchResult>> SearchAsync(
        string query,
        int limit,
        CancellationToken cancellationToken);
}

public sealed record VectorSearchResult(int ExpenseId, string Content, double Similarity);

public sealed class VectorStore(
    NpgsqlDataSource dataSource,
    EmbeddingService embeddingService) : IExpenseVectorStore
{
    public string RedactedConnectionString
    {
        get
        {
            var builder = new NpgsqlConnectionStringBuilder(dataSource.ConnectionString);
            if (!string.IsNullOrEmpty(builder.Password))
            {
                builder.Password = "***";
            }

            return builder.ConnectionString;
        }
    }

    public string TableName => "public.record_embeddings";

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using (var extensionCommand = new NpgsqlCommand(
            "CREATE EXTENSION IF NOT EXISTS vector;",
            connection))
        {
            await extensionCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await connection.ReloadTypesAsync(cancellationToken);

        await using var tableCommand = new NpgsqlCommand(
            """
            CREATE TABLE IF NOT EXISTS public.record_embeddings (
                expense_id integer PRIMARY KEY,
                content text NOT NULL,
                embedding vector(768) NOT NULL
            );
            """,
            connection);
        await tableCommand.ExecuteNonQueryAsync(cancellationToken);

        await using var migrationCommand = new NpgsqlCommand(
            """
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1
                    FROM information_schema.columns
                    WHERE table_schema = 'public'
                      AND table_name = 'record_embeddings'
                      AND column_name = 'record_id'
                ) AND NOT EXISTS (
                    SELECT 1
                    FROM information_schema.columns
                    WHERE table_schema = 'public'
                      AND table_name = 'record_embeddings'
                      AND column_name = 'expense_id'
                ) THEN
                    ALTER TABLE public.record_embeddings RENAME COLUMN record_id TO expense_id;
                END IF;
            END
            $$;
            """,
            connection);
        await migrationCommand.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task ClearAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "DELETE FROM public.record_embeddings;",
            connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<int> ReplaceAllAsync(
        IReadOnlyList<(int ExpenseId, string Content)> expenses,
        CancellationToken cancellationToken)
    {
        var records = new List<(int ExpenseId, string Content, Vector Embedding)>(expenses.Count);
        foreach (var expense in expenses)
        {
            records.Add((
                expense.ExpenseId,
                expense.Content,
                await embeddingService.GenerateAsync(expense.Content, cancellationToken)));
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var clearCommand = new NpgsqlCommand(
            "DELETE FROM public.record_embeddings;",
            connection,
            transaction))
        {
            await clearCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var record in records)
        {
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO public.record_embeddings (expense_id, content, embedding)
                VALUES (@expenseId, @content, @embedding)
                ON CONFLICT (expense_id) DO UPDATE
                SET content = EXCLUDED.content,
                    embedding = EXCLUDED.embedding;
                """,
                connection,
                transaction);
            command.Parameters.AddWithValue("expenseId", record.ExpenseId);
            command.Parameters.AddWithValue("content", record.Content);
            command.Parameters.AddWithValue("embedding", record.Embedding);
            var affectedRows = await command.ExecuteNonQueryAsync(cancellationToken);
            if (affectedRows != 1)
            {
                throw new InvalidOperationException(
                    $"Expected one record_embeddings row for expense {record.ExpenseId}, but wrote {affectedRows}.");
            }
        }

        await using (var countCommand = new NpgsqlCommand(
            "SELECT count(*) FROM public.record_embeddings;",
            connection,
            transaction))
        {
            var storedCount = Convert.ToInt32(
                await countCommand.ExecuteScalarAsync(cancellationToken),
                System.Globalization.CultureInfo.InvariantCulture);
            if (storedCount != expenses.Count)
            {
                throw new InvalidOperationException(
                    $"Expected {expenses.Count} rows in public.record_embeddings, but found {storedCount}.");
            }

            await transaction.CommitAsync(cancellationToken);
            return storedCount;
        }
    }

    public async Task SaveAsync(
        int expenseId,
        string content,
        CancellationToken cancellationToken)
    {
        var embedding = await embeddingService.GenerateAsync(content, cancellationToken);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO public.record_embeddings (expense_id, content, embedding)
            VALUES (@expenseId, @content, @embedding)
            ON CONFLICT (expense_id) DO UPDATE
            SET content = EXCLUDED.content,
                embedding = EXCLUDED.embedding;
            """,
            connection);
        command.Parameters.AddWithValue("expenseId", expenseId);
        command.Parameters.AddWithValue("content", content);
        command.Parameters.AddWithValue("embedding", embedding);
        var affectedRows = await command.ExecuteNonQueryAsync(cancellationToken);
        if (affectedRows != 1)
        {
            throw new InvalidOperationException(
                $"Expected one record_embeddings row for expense {expenseId}, but wrote {affectedRows}.");
        }
    }

    public async Task DeleteAsync(int expenseId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "DELETE FROM public.record_embeddings WHERE expense_id = @expenseId;",
            connection);
        command.Parameters.AddWithValue("expenseId", expenseId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<VectorSearchResult>> SearchAsync(
        string query,
        int limit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        var embedding = await embeddingService.GenerateAsync(query, cancellationToken);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT expense_id, content, 1 - (embedding <=> @embedding) AS similarity
            FROM public.record_embeddings
            ORDER BY embedding <=> @embedding
            LIMIT @limit;
            """,
            connection);
        command.Parameters.AddWithValue("embedding", embedding);
        command.Parameters.AddWithValue("limit", limit);

        var results = new List<VectorSearchResult>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new VectorSearchResult(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetDouble(2)));
        }

        return results;
    }
}

internal static class ExpenseVectorText
{
    public static string Format(ExpenseTracker.Models.Expense expense) =>
        $"{expense.Category} | {expense.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)} | " +
        $"{expense.Date:yyyy-MM-dd} | {expense.Comment}";
}
