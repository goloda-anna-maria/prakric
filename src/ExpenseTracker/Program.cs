using DotNetEnv;
using ExpenseTracker.Data;
using ExpenseTracker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.AspNetCore.Http.HttpResults;
using OllamaSharp;

Env.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddDbContext<ExpenseDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("Expenses"),
        npgsql => npgsql.UseVector()));
var ollamaEndpoint = builder.Configuration["Ollama:Endpoint"]
    ?? throw new InvalidOperationException("Ollama:Endpoint is not configured.");
var chatModel = builder.Configuration["Ollama:ChatModel"]
    ?? throw new InvalidOperationException("Ollama:ChatModel is not configured.");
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
builder.Services.AddSingleton<AiService>();
builder.Services.Configure<OllamaOptions>(builder.Configuration.GetSection("Ollama"));
builder.Services.AddHttpClient<IOllamaClient, OllamaClient>((serviceProvider, client) =>
{
    var options = serviceProvider.GetRequiredService<
        Microsoft.Extensions.Options.IOptions<OllamaOptions>>().Value;
    client.BaseAddress = new Uri(options.BaseUrl);
});
builder.Services.AddScoped<ICategorySuggestionService, CategorySuggestionService>();
builder.Services.AddScoped<ICommentQuestionService, CommentQuestionService>();
builder.Services.AddScoped<IMonthlyAnalysisService, MonthlyAnalysisService>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    app.MapGet(
        "/ai/test",
        async Task<Results<Ok<string>, ProblemHttpResult>> (AiService aiService) =>
        {
            try
            {
                var response = await aiService.AskAsync(
                    "Ти тестовий асистент. Відповідай коротко українською.",
                    "Підтвердь одним коротким реченням, що модель працює.");

                return TypedResults.Ok(response);
            }
            catch (HttpRequestException)
            {
                return TypedResults.Problem(
                    title: "Модель Ollama недоступна.",
                    detail: "Перевірте, що Ollama запущений і модель завантажена.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
            catch (TaskCanceledException)
            {
                return TypedResults.Problem(
                    title: "Час очікування відповіді Ollama вичерпано.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        })
        .WithName("TestAi")
        .WithSummary("Test the configured Ollama chat model")
        .WithDescription("Sends a short prompt to the configured Ollama model and returns its response.")
        .Produces<string>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
}

app.MapControllers();

app.Run();
