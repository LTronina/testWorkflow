using System.ClientModel;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Client;
using OpenAI;
using TwoAgentChat.Api.Models;
using TwoAgentChat.Api.Options;

namespace TwoAgentChat.Api.Services;

public sealed class TwoAgentChatWorkflowService
{
    private const int MinTurns = 1;
    private const int MaxAllowedTurns = 12;
    private const string HandoffMarker = "[READY_FOR_ADMIN]";
    private const string SimulationFallbackQuestion = "To jest symulacja procesu kredytowego. Zaczynamy od danych: jaka jest kwota kredytu w PLN?";

    private readonly ILogger<TwoAgentChatWorkflowService> _logger;
    private readonly LocalModelOptions _options;

    public TwoAgentChatWorkflowService(
        IOptions<LocalModelOptions> options,
        ILogger<TwoAgentChatWorkflowService> logger
    )
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ChatWorkflowResponse> RunAsync(
        ChatWorkflowRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);
        ValidateLocalModelConfiguration();

        var maxTurns = request.MaxTurns ?? _options.MaxTurns;
        var transcript = new List<ChatTranscriptTurn>();
        IChatClient chatClient = CreateChatClient();
        await using var mcpToolSession = await CreateMcpToolSessionAsync(cancellationToken);
        var creditOfficerTools = mcpToolSession?.CreditOfficerTools;
        var adminClerkTools = mcpToolSession?.AdminClerkTools;

        var creditOfficerAgent = new ChatClientAgent(
            chatClient,
            "creditOfficer",
            "CreditOfficer",
            BuildCreditOfficerInstructions(creditOfficerTools),
            creditOfficerTools,
            null,
            null);

        var adminClerkAgent = new ChatClientAgent(
            chatClient,
            "adminClerk",
            "AdminClerk",
            BuildAdminClerkInstructions(adminClerkTools),
            adminClerkTools,
            null,
            null);

        _logger.LogInformation(
            "Running two-agent workflow against local model {ModelId} at {Endpoint}.",
            _options.ModelId,
            _options.Endpoint);

        var creditOfficerExecutor = new CreditOfficerExecutor("CreditOfficer", creditOfficerAgent, transcript);
        var adminClerkExecutor = new AdminClerkExecutor("AdminClerk", adminClerkAgent, transcript);

        var workflow = new WorkflowBuilder(creditOfficerExecutor)
            .AddEdge(creditOfficerExecutor, adminClerkExecutor)
            .WithOutputFrom(adminClerkExecutor)
            .Build();

        var messages = new List<ChatMessage>();
        foreach (var turn in request.History ?? [])
        {
            var role = string.Equals(turn.Role, "user", StringComparison.OrdinalIgnoreCase)
                ? ChatRole.User
                : ChatRole.Assistant;
            messages.Add(new ChatMessage(role, turn.Content));
        }
        messages.Add(new ChatMessage(ChatRole.User, request.Message.Trim()));

        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(
            workflow,
            messages,
            cancellationToken: cancellationToken);

        await foreach (WorkflowEvent _ in run.WatchStreamAsync(cancellationToken))
        {
        }

        return new ChatWorkflowResponse(
            request.Message.Trim(),
            maxTurns,
            transcript,
                transcript.LastOrDefault()?.Message ?? string.Empty);
    }

    private async Task<McpToolSession?> CreateMcpToolSessionAsync(CancellationToken cancellationToken)
    {
        var mcpOptions = _options.McpServer;

        if (mcpOptions is null || string.IsNullOrWhiteSpace(mcpOptions.Endpoint))
        {
            return null;
        }

        var httpClient = new HttpClient();

        if (!string.IsNullOrWhiteSpace(mcpOptions.BearerToken))
        {
            httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", mcpOptions.BearerToken);
        }

        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(mcpOptions.Endpoint),
            },
            httpClient,
            null,
            true);

        var client = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
        var tools = await client.ListToolsAsync(cancellationToken: cancellationToken);

        if (!string.IsNullOrWhiteSpace(mcpOptions.ToolNamePrefix))
        {
            tools = tools
                .Select(tool => tool.WithName($"{mcpOptions.ToolNamePrefix}{tool.Name}"))
                .ToList();
        }

        var creditOfficerToolNames = CreateToolNameSet(mcpOptions.CreditOfficerToolNames);
        var adminClerkToolNames = CreateToolNameSet(mcpOptions.AdminClerkToolNames);

        ValidateToolAssignments(creditOfficerToolNames, adminClerkToolNames, mcpOptions.ToolNamePrefix);

        var availableTools = tools.Cast<AITool>().ToList();

        var creditOfficerTools = SelectConfiguredTools(
            creditOfficerToolNames,
            availableTools,
            mcpOptions.ToolNamePrefix);

        var adminClerkTools = SelectConfiguredTools(
            adminClerkToolNames,
            availableTools,
            mcpOptions.ToolNamePrefix);

        EnsureConfiguredToolsExist(
            creditOfficerToolNames,
            creditOfficerTools,
            availableTools,
            "creditOfficer",
            mcpOptions.ToolNamePrefix);
        EnsureConfiguredToolsExist(
            adminClerkToolNames,
            adminClerkTools,
            availableTools,
            "adminClerk",
            mcpOptions.ToolNamePrefix);

        _logger.LogInformation(
            "Loaded {ToolCount} MCP tools from {Endpoint}. CreditOfficer tools: {CreditOfficerToolCount}. AdminClerk tools: {AdminClerkToolCount}.",
            tools.Count,
            mcpOptions.Endpoint,
            creditOfficerTools.Count,
            adminClerkTools.Count);

        return new McpToolSession(client, creditOfficerTools, adminClerkTools);
    }

    private string BuildCreditOfficerInstructions(IList<AITool>? creditOfficerTools)
    {
        if (creditOfficerTools is null || creditOfficerTools.Count == 0)
        {
            return _options.CreditOfficerInstructions;
        }

        var toolNames = string.Join(", ", creditOfficerTools.Select(tool => tool.Name));

        return $"""
        {_options.CreditOfficerInstructions}

            Important behavior: do not refuse with generic policy text like "I cannot provide loans".
            Continue in simulation mode and ask for the next missing parameter.
            Your scenario: the client sends you messages directly. Ask ONE question per turn to collect the next missing parameter.
            Required parameters: loan type/purpose, amount (PLN), repayment period (months), client's monthly net income (PLN).
            When you have confirmed ALL four parameters, use the calculation tool for the monthly installment
            and the deadline tool for the application cut-off date. Then output {HandoffMarker} on the very
            first line of your response, followed by a concise loan summary. Do NOT output {HandoffMarker} before all four are confirmed.
            Available tools: {toolNames}.
        """;
    }

    private string BuildAdminClerkInstructions(IList<AITool>? adminClerkTools)
    {
        if (adminClerkTools is null || adminClerkTools.Count == 0)
        {
            return _options.AdminClerkInstructions;
        }

        var toolNames = string.Join(", ", adminClerkTools.Select(tool => tool.Name));

        return $"""
        {_options.AdminClerkInstructions}

            When you receive the {HandoffMarker} summary, call the document tool with the loan type extracted from it.
            Present the returned checklist clearly, one item per numbered line.
            Available tools: {toolNames}.
        """;
    }

    private static HashSet<string> CreateToolNameSet(IEnumerable<string>? toolNames)
    {
        return new HashSet<string>(
            toolNames?.Where(name => !string.IsNullOrWhiteSpace(name))
                ?? Enumerable.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);
    }

    private static void ValidateRequest(ChatWorkflowRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
        {
            throw new ArgumentException("The request message is required.", nameof(request));
        }

        if (request.MaxTurns is < MinTurns or > MaxAllowedTurns)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                $"MaxTurns must be between {MinTurns} and {MaxAllowedTurns}.");
        }
    }

    private void ValidateLocalModelConfiguration()
    {
        if (string.IsNullOrWhiteSpace(_options.Endpoint) || string.IsNullOrWhiteSpace(_options.ModelId))
        {
            throw new InvalidOperationException(
                "Set LocalModel:Endpoint and LocalModel:ModelId before calling /chat.");
        }

        if (_options.MaxTurns is < MinTurns or > MaxAllowedTurns)
        {
            throw new InvalidOperationException(
                $"LocalModel:MaxTurns must be between {MinTurns} and {MaxAllowedTurns}.");
        }
    }

    private static void ValidateToolAssignments(
        HashSet<string> creditOfficerToolNames,
        HashSet<string> adminClerkToolNames,
        string? toolNamePrefix)
    {
        var duplicateTools = creditOfficerToolNames
            .Select(name => NormalizeToolName(name, toolNamePrefix))
            .Intersect(
                adminClerkToolNames.Select(name => NormalizeToolName(name, toolNamePrefix)),
                StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (duplicateTools.Count > 0)
        {
            throw new InvalidOperationException(
                $"MCP tools cannot be assigned to both agents: {string.Join(", ", duplicateTools)}.");
        }
    }

    private static void EnsureConfiguredToolsExist(
        HashSet<string> configuredToolNames,
        IList<AITool> assignedTools,
        IList<AITool> availableTools,
        string agentName,
        string? toolNamePrefix)
    {
        if (configuredToolNames.Count == 0)
        {
            return;
        }

        var assignedToolNames = assignedTools
            .Select(tool => NormalizeToolName(tool.Name, toolNamePrefix))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missingTools = configuredToolNames
            .Where(toolName => !assignedToolNames.Contains(NormalizeToolName(toolName, toolNamePrefix)))
            .OrderBy(toolName => toolName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (missingTools.Count > 0)
        {
            var availableToolNames = string.Join(", ", availableTools.Select(tool => tool.Name).OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
            throw new InvalidOperationException(
                $"The configured {agentName} MCP tools were not found on the server: {string.Join(", ", missingTools)}. Available tools: {availableToolNames}.");
        }
    }

    private static List<AITool> SelectConfiguredTools(
        HashSet<string> configuredToolNames,
        IList<AITool> availableTools,
        string? toolNamePrefix)
    {
        if (configuredToolNames.Count == 0)
        {
            return [];
        }

        var selected = new List<AITool>();

        foreach (var configuredName in configuredToolNames)
        {
            var normalizedConfigured = NormalizeToolName(configuredName, toolNamePrefix);
            var matchedTool = availableTools.FirstOrDefault(
                tool => string.Equals(
                    NormalizeToolName(tool.Name, toolNamePrefix),
                    normalizedConfigured,
                    StringComparison.OrdinalIgnoreCase));

            if (matchedTool is null || selected.Any(tool => string.Equals(tool.Name, matchedTool.Name, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            selected.Add(matchedTool);
        }

        return selected;
    }

    private static string NormalizeToolName(string toolName, string? toolNamePrefix)
    {
        if (string.IsNullOrWhiteSpace(toolName))
        {
            return string.Empty;
        }

        var normalized = toolName.Trim();
        if (!string.IsNullOrWhiteSpace(toolNamePrefix)
            && normalized.StartsWith(toolNamePrefix, StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized.Substring(toolNamePrefix.Length);
        }

        var builder = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLowerInvariant(ch));
            }
        }

        return builder.ToString();
    }

    private IChatClient CreateChatClient()
    {
        var openAiClient = new OpenAIClient(
            new ApiKeyCredential(_options.ApiKey),
            new OpenAIClientOptions
            {
                Endpoint = new Uri(_options.Endpoint),
            });

        return openAiClient.GetChatClient(_options.ModelId).AsIChatClient();
    }

    private static bool IsLoanRefusal(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalized = text.ToLowerInvariant();

        return (normalized.Contains("i am an ai assistant")
                || normalized.Contains("safe and helpful ai assistant")
                || normalized.Contains("cannot provide loans")
                || normalized.Contains("not able to provide credit")
                || normalized.Contains("cannot grant credit")
                || normalized.Contains("nie mog") && normalized.Contains("kredyt"))
            && !normalized.Contains(HandoffMarker.ToLowerInvariant());
    }

    private static bool IsWorkflowQuestion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalized = text.ToLowerInvariant();

        var asksAmount = normalized.Contains("kwot") || normalized.Contains("amount") || normalized.Contains("pln");
        var asksTerm = normalized.Contains("okres") || normalized.Contains("term") || normalized.Contains("months") || normalized.Contains("mies");
        var asksPurpose = normalized.Contains("cel") || normalized.Contains("purpose") || normalized.Contains("loan type") || normalized.Contains("typ");
        var asksIncome = normalized.Contains("doch") || normalized.Contains("income") || normalized.Contains("salary") || normalized.Contains("net");

        var hasQuestionForm = normalized.Contains("?")
            || normalized.Contains("podaj")
            || normalized.Contains("jaka")
            || normalized.Contains("jakie")
            || normalized.Contains("please provide");

        return hasQuestionForm && (asksAmount || asksTerm || asksPurpose || asksIncome);
    }

    private sealed class McpToolSession(
        McpClient client,
        IList<AITool> creditOfficerTools,
        IList<AITool> adminClerkTools) : IAsyncDisposable
    {
        public IList<AITool> CreditOfficerTools { get; } = creditOfficerTools;

        public IList<AITool> AdminClerkTools { get; } = adminClerkTools;

        public async ValueTask DisposeAsync()
        {
            await client.DisposeAsync();
        }
    }

    private sealed class CreditOfficerExecutor(
        string id,
        AIAgent agent,
           ICollection<ChatTranscriptTurn> transcript
    ) : Executor<List<ChatMessage>>(id)
    {
        public override async ValueTask HandleAsync(
            List<ChatMessage> messages,
            IWorkflowContext context,
            CancellationToken cancellationToken = default
        )
        {
            var response = await agent.RunAsync(messages, cancellationToken: cancellationToken);
            var question = response.Text ?? string.Empty;

            if (IsLoanRefusal(question))
            {
                question = SimulationFallbackQuestion;
            }
            else if (!question.Contains(HandoffMarker, StringComparison.OrdinalIgnoreCase)
                && !IsWorkflowQuestion(question))
            {
                question = SimulationFallbackQuestion;
            }

            transcript.Add(new ChatTranscriptTurn("creditOfficer", question));

            var updatedMessages = new List<ChatMessage>(messages)
            {
                new(ChatRole.Assistant, question)
                {
                    MessageId = Guid.NewGuid().ToString(),
                },
            };

            // All parameters collected → hand off to admin clerk; otherwise return question to user.
            if (question.Contains(HandoffMarker, StringComparison.OrdinalIgnoreCase))
            {
                await context.SendMessageAsync(updatedMessages, cancellationToken: cancellationToken);
            }
            else
            {
                await context.YieldOutputAsync(updatedMessages, cancellationToken);
            }
        }
    }

    private sealed class AdminClerkExecutor(string id, AIAgent agent, ICollection<ChatTranscriptTurn> transcript)
        : Executor<List<ChatMessage>>(id)
    {
        public override async ValueTask HandleAsync(
            List<ChatMessage> messages,
            IWorkflowContext context,
            CancellationToken cancellationToken = default
        )
        {
            var response = await agent.RunAsync(messages, cancellationToken: cancellationToken);
            var answer = response.Text ?? string.Empty;
            transcript.Add(new ChatTranscriptTurn("adminClerk", answer));

            var updatedMessages = new List<ChatMessage>(messages)
            {
                new(ChatRole.User, answer),
            };

            await context.YieldOutputAsync(updatedMessages, cancellationToken);
        }
    }
}