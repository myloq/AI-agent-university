using AiAgentUniversity.Domain.Models;

namespace AiAgentUniversity.Domain.Interfaces;

public interface IChatCompletionClient
{
    Task<string> CompleteAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default);
}
