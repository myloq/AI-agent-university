using System.Net;
using System.Text;
using System.Text.Json;
using AiAgentUniversity.Data.Providers;
using AiAgentUniversity.Domain.Exceptions;
using AiAgentUniversity.Domain.Models;

namespace AiAgentUniversity.Tests;

public class OpenAiCompatibleChatClientTests
{
    private static (OpenAiCompatibleChatClient client, HttpClient http) Create(
        MockHttpMessageHandler handler)
    {
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        var client = new OpenAiCompatibleChatClient(
            http, "https://example.test/v1", "test-model", "sk-abc");
        return (client, http);
    }

    private static HttpResponseMessage OkJson(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($$"""
            {
              "choices": [
                { "message": { "role": "assistant", "content": "{{content}}" } }
              ]
            }
            """, Encoding.UTF8, "application/json")
    };

    [Fact]
    public async Task CompleteAsync_Success_SendsCorrectRequestAndParsesReply()
    {
        HttpRequestMessage? captured = null;
        string? capturedBody = null;

        var handler = new MockHttpMessageHandler(async (req, ct) =>
        {
            captured = req;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return OkJson("Привет!");
        });
        var (client, http) = Create(handler);
        using var _ = http;

        var messages = new List<ChatMessage>
        {
            ChatMessage.System("sys"),
            ChatMessage.User("hi"),
        };
        var result = await client.CompleteAsync(messages);

        Assert.Equal("Привет!", result);

        Assert.NotNull(captured);
        Assert.Equal(HttpMethod.Post, captured!.Method);
        Assert.Equal("https://example.test/v1/chat/completions", captured.RequestUri!.ToString());
        Assert.Contains(captured.Headers, h => h.Key == "Authorization" && h.Value.Contains("Bearer sk-abc"));
        Assert.Contains(captured.Headers, h => h.Key == "User-Agent");

        Assert.NotNull(capturedBody);
        using var doc = JsonDocument.Parse(capturedBody!);
        Assert.Equal("test-model", doc.RootElement.GetProperty("model").GetString());
        var msgs = doc.RootElement.GetProperty("messages");
        Assert.Equal(2, msgs.GetArrayLength());
        Assert.Equal("system", msgs[0].GetProperty("role").GetString());
        Assert.Equal("sys", msgs[0].GetProperty("content").GetString());
        Assert.Equal("user", msgs[1].GetProperty("role").GetString());
        Assert.Equal("hi", msgs[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task CompleteAsync_Timeout_ThrowsLlmTimeoutException()
    {
        var handler = new MockHttpMessageHandler((_, _) =>
            throw new TaskCanceledException("timeout", new TimeoutException()));
        var (client, http) = Create(handler);
        using var _ = http;

        await Assert.ThrowsAsync<LlmTimeoutException>(
            () => client.CompleteAsync(new[] { ChatMessage.User("x") }));
    }

    [Fact]
    public async Task CompleteAsync_NetworkError_ThrowsLlmNetworkException()
    {
        var handler = new MockHttpMessageHandler((_, _) =>
            throw new HttpRequestException("refused"));
        var (client, http) = Create(handler);
        using var _ = http;

        await Assert.ThrowsAsync<LlmNetworkException>(
            () => client.CompleteAsync(new[] { ChatMessage.User("x") }));
    }

    [Fact]
    public async Task CompleteAsync_BadStatus_ThrowsLlmStatusException()
    {
        var handler = new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.Unauthorized) { ReasonPhrase = "Unauthorized" });
        var (client, http) = Create(handler);
        using var _ = http;

        var ex = await Assert.ThrowsAsync<LlmStatusException>(
            () => client.CompleteAsync(new[] { ChatMessage.User("x") }));
        Assert.Equal(401, ex.StatusCode);
    }

    [Fact]
    public async Task CompleteAsync_InvalidJson_ThrowsLlmInvalidResponseException()
    {
        var handler = new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html/>", Encoding.UTF8, "text/html"),
            });
        var (client, http) = Create(handler);
        using var _ = http;

        await Assert.ThrowsAsync<LlmInvalidResponseException>(
            () => client.CompleteAsync(new[] { ChatMessage.User("x") }));
    }

    [Fact]
    public async Task CompleteAsync_EmptyContent_ThrowsLlmEmptyResponseException()
    {
        var handler = new MockHttpMessageHandler(_ => OkJson(string.Empty));
        var (client, http) = Create(handler);
        using var _ = http;

        await Assert.ThrowsAsync<LlmEmptyResponseException>(
            () => client.CompleteAsync(new[] { ChatMessage.User("x") }));
    }

    [Fact]
    public async Task CompleteAsync_NoChoices_ThrowsLlmEmptyResponseException()
    {
        var handler = new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{ "choices": [] }""", Encoding.UTF8, "application/json"),
            });
        var (client, http) = Create(handler);
        using var _ = http;

        await Assert.ThrowsAsync<LlmEmptyResponseException>(
            () => client.CompleteAsync(new[] { ChatMessage.User("x") }));
    }

    [Fact]
    public void Constructor_EmptyBaseUrl_Throws()
    {
        using var http = new HttpClient();
        Assert.Throws<ArgumentException>(() =>
            new OpenAiCompatibleChatClient(http, "", "m", "k"));
    }
}
