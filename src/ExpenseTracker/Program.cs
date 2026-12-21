using DotNetEnv;
using ExpenseTracker.Data;
using ExpenseTracker.Models;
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
        async Task<Ok<ExpenseCategoryResult>> (AiService aiService) =>
        {
            var response = await aiService.GetCategoryAsync(
                "Купив молоко, хліб і яйця в супермаркеті.");

            return TypedResults.Ok(response);
        })
        .WithName("TestAi")
        .WithSummary("Test the configured Ollama expense category classifier")
        .WithDescription("Classifies a sample expense comment and returns a validated structured result.")
        .Produces<ExpenseCategoryResult>(StatusCodes.Status200OK);
}

app.MapControllers();

app.Run();
