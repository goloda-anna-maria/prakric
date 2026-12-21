using System.Text.Json;
using System.Threading.RateLimiting;
using DotNetEnv;
using ExpenseTracker.Data;
using ExpenseTracker.Eval;
using ExpenseTracker.Models;
using ExpenseTracker.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Http.Resilience;
using Npgsql;
using OllamaSharp;

var envPath = new[]
{
    Path.Combine(Directory.GetCurrentDirectory(), ".env"),
    Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".env"))
}.FirstOrDefault(File.Exists);

if (envPath is not null)
{
    Env.Load(envPath);
}

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Expenses");
var ragConnectionString = builder.Configuration.GetConnectionString("Rag");

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("ai", limiterOptions =>
    {
        limiterOptions.PermitLimit = 10;
        limiterOptions.Window = TimeSpan.FromMinutes(1);
        limiterOptions.QueueLimit = 0;
        limiterOptions.AutoReplenishment = true;
    });
});
builder.Services.AddDbContext<ExpenseDbContext>(options =>
    options.UseNpgsql(
        connectionString,
        npgsql => npgsql.UseVector()));
var ollamaEndpoint = builder.Configuration["Ollama:Endpoint"]
    ?? "http://localhost:11434";
var chatModel = builder.Configuration["Ollama:ChatModel"]
    ?? "qwen3:4b-instruct";
var embeddingModel = builder.Configuration["Ollama:EmbeddingModel"]
    ?? "embeddinggemma";
builder.Services.AddHttpClient("ollama", client =>
{
    client.BaseAddress = new Uri(ollamaEndpoint);
    client.Timeout = Timeout.InfiniteTimeSpan;
})
.AddStandardResilienceHandler(options =>
{
    options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(90);
    options.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(4);
    options.CircuitBreaker.SamplingDuration = TimeSpan.FromMinutes(3);
    options.Retry.MaxRetryAttempts = 2;
});
builder.Services.AddHttpClient<IOllamaClient, OllamaClient>("ollama");
builder.Services.AddScoped<IChatClient>(serviceProvider =>
    new OllamaApiClient(
        serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient("ollama"),
        chatModel));
builder.Services.AddScoped<AiService>();
builder.Services.AddScoped(serviceProvider =>
    new EmbeddingService(
        serviceProvider.GetRequiredService<IHttpClientFactory>(),
        embeddingModel));
builder.Services.AddSingleton<NpgsqlDataSource>(_ =>
{
    if (string.IsNullOrWhiteSpace(ragConnectionString))
    {
        throw new InvalidOperationException(
            "ConnectionStrings:Rag is not configured.");
    }

    var dataSourceBuilder = new NpgsqlDataSourceBuilder(ragConnectionString);
    dataSourceBuilder.UseVector();
    return dataSourceBuilder.Build();
});
builder.Services.AddScoped<VectorStore>();
builder.Services.AddScoped<IExpenseVectorStore>(serviceProvider =>
    serviceProvider.GetRequiredService<VectorStore>());
builder.Services.AddScoped<IRagService, RagService>();
builder.Services.Configure<OllamaOptions>(options =>
{
    options.BaseUrl = ollamaEndpoint;
    options.Model = chatModel;
});
builder.Services.AddScoped<ICategorySuggestionService, CategorySuggestionService>();
builder.Services.AddScoped<ICommentQuestionService, CommentQuestionService>();
builder.Services.AddScoped<IMonthlyAnalysisService, MonthlyAnalysisService>();

var app = builder.Build();

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (EmbeddingUnavailableException exception)
    {
        app.Logger.LogError(exception, "Could not generate an expense embedding.");
        await WriteAiUnavailableResponse(context);
    }
    catch (Exception exception) when (ContainsPostgresException(exception))
    {
        app.Logger.LogError(exception, "PostgreSQL request failed.");
        await WriteDatabaseUnavailableResponse(context);
    }
    catch (InvalidOperationException exception) when (string.IsNullOrWhiteSpace(connectionString))
    {
        app.Logger.LogError(exception, "The database connection string is not configured.");
        await WriteDatabaseUnavailableResponse(context);
    }
});

app.UseRouting();
app.UseRateLimiter();
app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapGet("/ai/eval", async (
        AiService aiService,
        CancellationToken cancellationToken) =>
    {
        var casesPath = Path.Combine(AppContext.BaseDirectory, "Eval", "ai1-cases.json");
        var casesJson = await File.ReadAllTextAsync(casesPath, cancellationToken);
        var cases = JsonSerializer.Deserialize<EvalCase[]>(
            casesJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("AI-1 evaluation cases are empty or invalid.");

        if (cases.Length == 0)
        {
            throw new InvalidDataException("AI-1 evaluation requires at least one case.");
        }

        var results = new List<object>(cases.Length);
        var passedCount = 0;
        foreach (var evalCase in cases)
        {
            var suggestion = await aiService.GetCategorySuggestionAsync(
                evalCase.Input,
                cancellationToken);
            var isAllowedCategory = ExpenseCategories.TryNormalize(
                suggestion.Category,
                out var normalizedCategory);
            var passed = suggestion.IsAvailable && isAllowedCategory;
            if (passed)
            {
                passedCount++;
            }

            results.Add(new
            {
                evalCase.Name,
                InputLength = evalCase.Input.Length,
                Category = isAllowedCategory ? normalizedCategory : suggestion.Category,
                suggestion.IsAvailable,
                Passed = passed,
                suggestion.Reason
            });
        }

        return Results.Ok(new
        {
            TotalCases = cases.Length,
            PassedCases = passedCount,
            PassRate = (double)passedCount / cases.Length,
            PassRatePercent = Math.Round(100d * passedCount / cases.Length, 2),
            Results = results
        });
    })
    .WithName("EvaluateAi1")
    .WithSummary("Runs the local AI-1 evaluation cases and reports the allowed-category pass rate.")
    .RequireRateLimiting("ai");
}

app.MapControllers();

if (string.IsNullOrWhiteSpace(connectionString))
{
    app.Logger.LogError(
        "Database initialization skipped: ConnectionStrings:Expenses is not configured.");
}
else
{
    try
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ExpenseDbContext>();
        await db.Database.EnsureCreatedAsync();
        await scope.ServiceProvider
            .GetRequiredService<VectorStore>()
            .InitializeAsync(CancellationToken.None);
        app.Logger.LogInformation("PostgreSQL database schema is ready.");
    }
    catch (Exception exception) when (ContainsPostgresException(exception))
    {
        app.Logger.LogError(
            exception,
            "Could not initialize PostgreSQL. The application will start, but database requests will return 503.");
    }
}

app.Run();

static bool ContainsPostgresException(Exception exception)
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

static Task WriteDatabaseUnavailableResponse(HttpContext context)
{
    if (context.Response.HasStarted)
    {
        throw new InvalidOperationException("The response has already started.");
    }

    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
    return context.Response.WriteAsJsonAsync(new ProblemDetails
    {
        Status = StatusCodes.Status503ServiceUnavailable,
        Title = "База даних недоступна",
        Detail = "Перевірте, що PostgreSQL запущений, рядок підключення налаштований, а схема бази даних ініціалізована."
    });
}

static Task WriteAiUnavailableResponse(HttpContext context)
{
    if (context.Response.HasStarted)
    {
        throw new InvalidOperationException("The response has already started.");
    }

    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
    return context.Response.WriteAsJsonAsync(new ProblemDetails
    {
        Status = StatusCodes.Status503ServiceUnavailable,
        Title = "AI embedding недоступний",
        Detail = "Переконайтеся, що Ollama запущений і модель embeddinggemma доступна."
    });
}
