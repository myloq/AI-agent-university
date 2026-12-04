using AiAgentUniversity.App.Cli;
using AiAgentUniversity.Domain.Exceptions;
using AiAgentUniversity.Domain.Interfaces;
using AiAgentUniversity.Domain.Models;
using AiAgentUniversity.Domain.Services;

namespace AiAgentUniversity.Tests;

public class CommandProcessorTests
{
    private sealed class FakeProductInfoProvider : IProductInfoProvider
    {
        private readonly Func<string, Task<ProductInfo?>> _impl;
        public FakeProductInfoProvider(Func<string, Task<ProductInfo?>> impl) => _impl = impl;
        public Task<ProductInfo?> LookupAsync(string query, CancellationToken ct = default) => _impl(query);
    }

    private static CommandProcessor CreateProcessor(IProductInfoProvider provider)
        => new(new ProductService(new FakeStorage()), provider);

    [Fact]
    public async Task Lookup_NoArguments_ReturnsError()
    {
        var processor = CreateProcessor(new FakeProductInfoProvider(_ =>
            throw new InvalidOperationException("провайдер не должен вызываться")));

        var result = await processor.ExecuteAsync(new ParsedCommand("lookup", Array.Empty<string>()));

        Assert.False(result.ShouldExit);
        Assert.Single(result.Lines);
        Assert.Contains("использование: lookup", result.Lines[0]);
    }

    [Fact]
    public async Task Lookup_Success_JoinsArgsAndFormatsOutput()
    {
        string? capturedQuery = null;
        var processor = CreateProcessor(new FakeProductInfoProvider(q =>
        {
            capturedQuery = q;
            return Task.FromResult<ProductInfo?>(new ProductInfo(
                "Whole Milk", "Valio", "b", "Dairies, Milks", "1 L"));
        }));

        var result = await processor.ExecuteAsync(new ParsedCommand(
            "lookup", new[] { "whole", "milk" }));

        Assert.Equal("whole milk", capturedQuery);
        Assert.Single(result.Lines);
        Assert.Contains("Whole Milk", result.Lines[0]);
        Assert.Contains("Valio", result.Lines[0]);
        Assert.Contains("B", result.Lines[0]);              // Nutri-Score приведён к верхнему регистру
        Assert.Contains("Dairies, Milks", result.Lines[0]);
        Assert.Contains("1 L", result.Lines[0]);
    }

    [Fact]
    public async Task Lookup_NotFound_ReturnsOkWithMessage()
    {
        var processor = CreateProcessor(new FakeProductInfoProvider(_ =>
            Task.FromResult<ProductInfo?>(null)));

        var result = await processor.ExecuteAsync(new ParsedCommand(
            "lookup", new[] { "unknown" }));

        Assert.Single(result.Lines);
        Assert.Contains("ничего не найдено", result.Lines[0]);
        Assert.DoesNotContain("[ошибка]", result.Lines[0]);
    }

    [Fact]
    public async Task Lookup_Timeout_ReturnsTimeoutError()
    {
        var processor = CreateProcessor(new FakeProductInfoProvider(_ =>
            throw new ApiTimeoutException("timeout")));

        var result = await processor.ExecuteAsync(new ParsedCommand(
            "lookup", new[] { "milk" }));

        Assert.Single(result.Lines);
        Assert.Contains("превышено время ожидания", result.Lines[0]);
    }

    [Fact]
    public async Task Lookup_NetworkError_ReturnsNetworkError()
    {
        var processor = CreateProcessor(new FakeProductInfoProvider(_ =>
            throw new ApiNetworkException("dns")));

        var result = await processor.ExecuteAsync(new ParsedCommand(
            "lookup", new[] { "milk" }));

        Assert.Contains("сетевая ошибка", result.Lines[0]);
    }

    [Fact]
    public async Task Lookup_BadStatus_ReturnsStatusErrorWithCode()
    {
        var processor = CreateProcessor(new FakeProductInfoProvider(_ =>
            throw new ApiStatusException(503, "Service Unavailable")));

        var result = await processor.ExecuteAsync(new ParsedCommand(
            "lookup", new[] { "milk" }));

        Assert.Contains("503", result.Lines[0]);
    }

    [Fact]
    public async Task Lookup_InvalidResponse_ReturnsInvalidResponseError()
    {
        var processor = CreateProcessor(new FakeProductInfoProvider(_ =>
            throw new ApiInvalidResponseException("bad json")));

        var result = await processor.ExecuteAsync(new ParsedCommand(
            "lookup", new[] { "milk" }));

        Assert.Contains("некорректный ответ API", result.Lines[0]);
    }

    [Fact]
    public async Task Help_MentionsLookupCommand()
    {
        var processor = CreateProcessor(new FakeProductInfoProvider(_ =>
            Task.FromResult<ProductInfo?>(null)));

        var result = await processor.ExecuteAsync(new ParsedCommand("help", Array.Empty<string>()));

        Assert.Contains(result.Lines, l => l.Contains("lookup"));
    }
}
