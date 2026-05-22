namespace TwoAgentChat.Api.Models;

public sealed record ChatWorkflowResponse(
    string SeedMessage,
    int MaxTurns,
    IReadOnlyList<ChatTranscriptTurn> Transcript,
    string FinalReply
);

public sealed record ChatTranscriptTurn(string Speaker, string Message);