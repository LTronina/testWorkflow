using Microsoft.AspNetCore.Builder;
using ModelContextProtocol.AspNetCore;
using TwoAgentChat.Api.Models;
using TwoAgentChat.Api.Options;
using TwoAgentChat.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<LocalModelOptions>(
    builder.Configuration.GetSection(LocalModelOptions.SectionName));
builder.Services.AddProblemDetails();
builder.Services.AddScoped<TwoAgentChatWorkflowService>();
builder.Services.AddMcpServer().WithHttpTransport().WithTools<LoanMcpTools>();

var app = builder.Build();

app.UseExceptionHandler();

// app.MapGet("/", () =>
//     Results.Ok(
//         new
//         {
//             service = "TwoAgentChat.Api",
//             description = "Runs a two-agent chat workflow backed by a local Docker-hosted model.",
//             endpoints = new[] { "POST /chat" },
//         }));

app.MapPost(
    "/chat",
    async (
        ChatWorkflowRequest request,
        TwoAgentChatWorkflowService workflowService,
        CancellationToken cancellationToken
    ) =>
    {
        if (string.IsNullOrWhiteSpace(request.Message))
        {
            return Results.BadRequest(new { error = "The request message is required." });
        }

        if (request.MaxTurns is <= 0 or > 12)
        {
            return Results.BadRequest(new { error = "MaxTurns must be between 1 and 12." });
        }

        var response = await workflowService.RunAsync(request, cancellationToken);
        return Results.Ok(response);
    });

app.MapMcp("/mcp");

app.Run();
