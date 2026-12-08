using AiAgentUniversity.Domain.Interfaces;
using AiAgentUniversity.Domain.Models;

namespace AiAgentUniversity.Domain.Services;

public class ChatSession
{
    public const string SystemPrompt =
        "Ты — дружелюбный помощник по учёту домашних продуктов и запасов. " +
        "Помогай пользователю планировать покупки, подсказывай, какие продукты " +
        "использовать в первую очередь, предлагай рецепты из имеющихся продуктов, " +
        "напоминай о сроках годности. Отвечай кратко, по делу, на русском языке.";

    public const int MaxHistoryPairs = 10;

    private readonly IChatCompletionClient _client;
    private readonly List<ChatMessage> _history = new();

    public ChatSession(IChatCompletionClient client)
        => _client = client ?? throw new ArgumentNullException(nameof(client));

    public IReadOnlyList<ChatMessage> History => _history;

    public void Clear() => _history.Clear();

    public async Task<string> SendAsync(string userInput, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userInput))
            throw new ArgumentException("Сообщение не должно быть пустым.", nameof(userInput));

        var request = BuildRequestMessages(userInput);
        var reply = await _client.CompleteAsync(request, ct).ConfigureAwait(false);

        _history.Add(ChatMessage.User(userInput));
        _history.Add(ChatMessage.Assistant(reply));

        var excess = _history.Count - MaxHistoryPairs * 2;
        if (excess > 0) _history.RemoveRange(0, excess);

        return reply;
    }

    private List<ChatMessage> BuildRequestMessages(string current)
    {
        var list = new List<ChatMessage>(_history.Count + 2) { ChatMessage.System(SystemPrompt) };
        list.AddRange(_history);
        list.Add(ChatMessage.User(current));
        return list;
    }
}
