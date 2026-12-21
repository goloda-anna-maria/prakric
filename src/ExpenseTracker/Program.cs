using DotNetEnv;
using ExpenseTracker.Data;
using ExpenseTracker.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Npgsql;
using OllamaSharp;
using Pgvector;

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
builder.Services.AddSingleton<HttpClient>(_ =>
{
    return new HttpClient
    {
        BaseAddress = new Uri(ollamaEndpoint),
        Timeout = TimeSpan.FromMinutes(3)
    };
});
builder.Services.AddSingleton<IChatClient>(serviceProvider =>
    new OllamaApiClient(serviceProvider.GetRequiredService<HttpClient>(), chatModel));
builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(_ =>
    new OllamaApiClient(
        new HttpClient
        {
            BaseAddress = new Uri(ollamaEndpoint),
            Timeout = TimeSpan.FromMinutes(3)
        },
        embeddingModel));
builder.Services.AddSingleton<AiService>();
builder.Services.AddSingleton<EmbeddingService>();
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
builder.Services.AddSingleton<VectorStore>();
builder.Services.AddSingleton<IExpenseVectorStore>(serviceProvider =>
    serviceProvider.GetRequiredService<VectorStore>());
builder.Services.AddScoped<IRagService, RagService>();
builder.Services.Configure<OllamaOptions>(options =>
{
    options.BaseUrl = ollamaEndpoint;
    options.Model = chatModel;
});
builder.Services.AddHttpClient<IOllamaClient, OllamaClient>((serviceProvider, client) =>
{
    var options = serviceProvider.GetRequiredService<
        Microsoft.Extensions.Options.IOptions<OllamaOptions>>().Value;
    client.BaseAddress = new Uri(options.BaseUrl);
    client.Timeout = TimeSpan.FromMinutes(3);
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

app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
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
