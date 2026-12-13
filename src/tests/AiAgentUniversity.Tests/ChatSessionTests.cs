using AiAgentUniversity.Domain.Interfaces;
using AiAgentUniversity.Domain.Models;
using AiAgentUniversity.Domain.Services;

namespace AiAgentUniversity.Tests;

public class ChatSessionTests
{
    private sealed class FakeChatClient : IChatCompletionClient
    {
        public List<IReadOnlyList<ChatMessage>> Requests { get; } = new();
        public string Response { get; set; } = "ok";
        public Exception? Error { get; set; }

        public Task<string> CompleteAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default)
        {
            Requests.Add(messages.ToList());
            if (Error is not null) throw Error;
            return Task.FromResult(Response);
        }
    }

    [Fact]
    public async Task SendAsync_FirstMessage_IncludesSystemPromptAndUser()
    {
        var fake = new FakeChatClient { Response = "Hello" };
        var session = new ChatSession(fake);

        var reply = await session.SendAsync("hi");

        Assert.Equal("Hello", reply);
        var req = Assert.Single(fake.Requests);
        Assert.Equal(2, req.Count);
        Assert.Equal("system", req[0].Role);
        Assert.Equal(ChatSession.SystemPrompt, req[0].Content);
        Assert.Equal("user", req[1].Role);
        Assert.Equal("hi", req[1].Content);
    }

    [Fact]
    public async Task SendAsync_SecondMessage_IncludesPreviousExchange()
    {
        var fake = new FakeChatClient { Response = "answer1" };
        var session = new ChatSession(fake);

        await session.SendAsync("question1");
        fake.Response = "answer2";
        await session.SendAsync("question2");

        var req = fake.Requests[1];
        Assert.Equal(4, req.Count);
        Assert.Equal("system", req[0].Role);
        Assert.Equal("user", req[1].Role);
        Assert.Equal("question1", req[1].Content);
        Assert.Equal("assistant", req[2].Role);
        Assert.Equal("answer1", req[2].Content);
        Assert.Equal("user", req[3].Role);
        Assert.Equal("question2", req[3].Content);
    }

    [Fact]
    public async Task SendAsync_OnError_DoesNotChangeHistory()
    {
        var fake = new FakeChatClient { Response = "answer1" };
        var session = new ChatSession(fake);

        await session.SendAsync("q1");
        Assert.Equal(2, session.History.Count);

        fake.Error = new InvalidOperationException("boom");
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SendAsync("q2"));

        Assert.Equal(2, session.History.Count);
        Assert.Equal("q1", session.History[0].Content);
        Assert.Equal("answer1", session.History[1].Content);
    }

    [Fact]
    public async Task Clear_RemovesAllHistory()
    {
        var fake = new FakeChatClient();
        var session = new ChatSession(fake);

        await session.SendAsync("q1");
        Assert.NotEmpty(session.History);

        session.Clear();
        Assert.Empty(session.History);

        await session.SendAsync("q2");
        var req = fake.Requests.Last();
        Assert.Equal(2, req.Count); // system + new user only
        Assert.Equal("q2", req[1].Content);
    }

    [Fact]
    public async Task SendAsync_TrimsHistoryToMaxPairs()
    {
        var fake = new FakeChatClient();
        var session = new ChatSession(fake);

        for (var i = 0; i < 15; i++)
            await session.SendAsync($"q{i}");

        Assert.Equal(ChatSession.MaxHistoryPairs * 2, session.History.Count);
        // Первая сохранённая реплика — первая из оставшихся 10 пар = q5
        Assert.Equal("q5", session.History[0].Content);
    }

    [Fact]
    public async Task SendAsync_EmptyInput_Throws()
    {
        var fake = new FakeChatClient();
        var session = new ChatSession(fake);

        await Assert.ThrowsAsync<ArgumentException>(() => session.SendAsync("  "));
        Assert.Empty(fake.Requests);
    }
}
