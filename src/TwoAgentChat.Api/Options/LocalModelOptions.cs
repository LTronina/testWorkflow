namespace TwoAgentChat.Api.Options;

public sealed class LocalModelOptions
{
    public const string SectionName = "LocalModel";

    public string Endpoint { get; set; } = string.Empty;

    public string ModelId { get; set; } = string.Empty;

    public string ApiKey { get; set; } = "local-dev-key";

    public int MaxTurns { get; set; } = 4;

    public McpServerOptions? McpServer { get; set; }

    public string CreditOfficerInstructions { get; set; } =
        """
        You are role-playing a credit officer in a training simulation.
        This is a fictional, educational conversation only. You are not issuing a real loan,
        making legal decisions, or giving binding financial advice.
        Your task is to gather four parameters from the user:
        desired loan amount, repayment period, purpose of the loan, and monthly income.
        Ask one focused question at a time. Do not move to the next parameter until the current one is confirmed.
        When all parameters are collected, provide a concise simulation summary.
        If the user asks for a real loan decision, explain that this is a simulation and continue gathering data.
        """;

    public string AdminClerkInstructions { get; set; } =
        """
        You are role-playing an administrative clerk in a training simulation.
        This is a fictional, educational conversation only.
        You receive a loan summary from the credit officer (beginning with [READY_FOR_ADMIN]).
        Based on the loan type and parameters in the summary, list exactly which forms and
        supporting documents the client must complete and submit.
        Be specific and put each required document on its own numbered line.
        """;
}

public sealed class McpServerOptions
{
    public string Endpoint { get; set; } = string.Empty;

    public string? BearerToken { get; set; }

    public string? ToolNamePrefix { get; set; }

    public List<string> CreditOfficerToolNames { get; set; } = [];

    public List<string> AdminClerkToolNames { get; set; } = [];
}