using AiAgentUniversity.App.Cli;
using AiAgentUniversity.Domain.Exceptions;
using AiAgentUniversity.Domain.Interfaces;
using AiAgentUniversity.Domain.Models;
using AiAgentUniversity.Domain.Services;

namespace AiAgentUniversity.Tests;

public class CommandProcessorChatTests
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

    private sealed class NullProductInfoProvider : IProductInfoProvider
    {
        public Task<ProductInfo?> LookupAsync(string query, CancellationToken ct = default)
            => Task.FromResult<ProductInfo?>(null);
    }

    private static CommandProcessor CreateProcessor(Func<IChatCompletionClient?> factory)
        => new(new ProductService(new FakeStorage()), new NullProductInfoProvider(), factory);

    private static ParsedCommand Parse(string line) => CommandParser.Parse(line);

    [Fact]
    public async Task Chat_NoFactory_ReportsConfigError()
    {
        var processor = CreateProcessor(() => null);
        var result = await processor.ExecuteAsync(Parse("chat"));

        Assert.Single(result.Lines);
        Assert.Contains("LLM_BASE_URL", result.Lines[0]);
    }

    [Fact]
    public async Task Chat_WithFactory_StartsSession()
    {
        var processor = CreateProcessor(() => new FakeChatClient());
        var result = await processor.ExecuteAsync(Parse("chat"));

        Assert.Single(result.Lines);
        Assert.Contains("Чат запущен", result.Lines[0]);
    }

    [Fact]
    public async Task Chat_Help_MentionsChatCommand()
    {
        var processor = CreateProcessor(() => null);
        var result = await processor.ExecuteAsync(Parse("help"));

        Assert.Contains(result.Lines, l => l.Contains("chat"));
    }

    [Fact]
    public async Task InChat_Message_GoesToLlm()
    {
        var fake = new FakeChatClient { Response = "model-reply" };
        var processor = CreateProcessor(() => fake);

        await processor.ExecuteAsync(Parse("chat"));
        var result = await processor.ExecuteAsync(Parse("hello model"));

        Assert.Single(result.Lines);
        Assert.Equal("model-reply", result.Lines[0]);
        Assert.Single(fake.Requests);
        Assert.Equal("hello model", fake.Requests[0][^1].Content);
    }

    [Fact]
    public async Task InChat_RegularCommand_NotDispatched()
    {
        // В режиме чата "list" должен уйти в LLM, а не выполниться как команда агента
        var fake = new FakeChatClient { Response = "llm" };
        var processor = CreateProcessor(() => fake);

        await processor.ExecuteAsync(Parse("chat"));
        var result = await processor.ExecuteAsync(Parse("list"));

        Assert.Equal("llm", result.Lines[0]);
        Assert.Single(fake.Requests);
    }

    [Fact]
    public async Task InChat_Clear_HandledLocally()
    {
        var fake = new FakeChatClient { Response = "r1" };
        var processor = CreateProcessor(() => fake);

        await processor.ExecuteAsync(Parse("chat"));
        await processor.ExecuteAsync(Parse("first"));
        var result = await processor.ExecuteAsync(Parse("/clear"));

        Assert.Contains("очищена", result.Lines[0]);
        // Запрос к LLM не должен уходить на /clear
        Assert.Single(fake.Requests);

        await processor.ExecuteAsync(Parse("second"));
        var lastReq = fake.Requests.Last();
        Assert.Equal(2, lastReq.Count); // system + "second", старое ушло
        Assert.DoesNotContain(lastReq, m => m.Content == "first");
    }

    [Fact]
    public async Task InChat_Exit_ReturnsToNormalCommands()
    {
        var fake = new FakeChatClient();
        var processor = CreateProcessor(() => fake);

        await processor.ExecuteAsync(Parse("chat"));
        var exit = await processor.ExecuteAsync(Parse("/exit"));
        Assert.Contains("Выход", exit.Lines[0]);

        // Теперь "help" должен работать как обычная команда
        var help = await processor.ExecuteAsync(Parse("help"));
        Assert.Contains(help.Lines, l => l.Contains("add"));
    }

    [Fact]
    public async Task InChat_UnknownSlashCommand_ReportsError()
    {
        var fake = new FakeChatClient();
        var processor = CreateProcessor(() => fake);

        await processor.ExecuteAsync(Parse("chat"));
        var result = await processor.ExecuteAsync(Parse("/foo"));

        Assert.Contains("неизвестная команда чата", result.Lines[0]);
        Assert.Empty(fake.Requests);
    }

    [Fact]
    public async Task InChat_LlmTimeout_ReportsErrorAndSessionContinues()
    {
        var fake = new FakeChatClient { Error = new LlmTimeoutException("t") };
        var processor = CreateProcessor(() => fake);

        await processor.ExecuteAsync(Parse("chat"));
        var result = await processor.ExecuteAsync(Parse("q1"));

        Assert.Contains("превышено время ожидания", result.Lines[0]);

        // История не должна содержать q1 после сбоя
        fake.Error = null;
        fake.Response = "answer2";
        await processor.ExecuteAsync(Parse("q2"));

        var req = fake.Requests.Last();
        Assert.Equal(2, req.Count); // system + q2, без q1
        Assert.Equal("q2", req[^1].Content);
    }

    [Fact]
    public async Task InChat_LlmStatus_ReportsError()
    {
        var fake = new FakeChatClient { Error = new LlmStatusException(503, "Service Unavailable") };
        var processor = CreateProcessor(() => fake);

        await processor.ExecuteAsync(Parse("chat"));
        var result = await processor.ExecuteAsync(Parse("q"));

        Assert.Contains("503", result.Lines[0]);
    }

    [Fact]
    public async Task InChat_EmptyResponse_ReportsError()
    {
        var fake = new FakeChatClient { Error = new LlmEmptyResponseException("пусто") };
        var processor = CreateProcessor(() => fake);

        await processor.ExecuteAsync(Parse("chat"));
        var result = await processor.ExecuteAsync(Parse("q"));

        Assert.Contains("пусто", result.Lines[0]);
    }

    [Fact]
    public async Task Chat_ExtraArguments_ReportError()
    {
        var processor = CreateProcessor(() => new FakeChatClient());
        var result = await processor.ExecuteAsync(Parse("chat extra"));

        Assert.Contains("использование: chat", result.Lines[0]);
    }
}
