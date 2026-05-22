namespace TwoAgentChat.Api.Models;

public sealed record HistoryMessage(string Role, string Content);

public sealed record ChatWorkflowRequest(
	string Message,
	IReadOnlyList<HistoryMessage>? History = null,
	int? MaxTurns = null);