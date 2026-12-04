using System.Net;
using System.Text;
using AiAgentUniversity.Data.Providers;
using AiAgentUniversity.Domain.Exceptions;
using AiAgentUniversity.Domain.Interfaces;

namespace AiAgentUniversity.Tests;

public class OpenFoodFactsProductInfoProviderTests
{
    private static (OpenFoodFactsProductInfoProvider provider, HttpClient client)
        CreateProvider(MockHttpMessageHandler handler)
    {
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        return (new OpenFoodFactsProductInfoProvider(client), client);
    }

    [Fact]
    public async Task LookupAsync_Success_SendsCorrectRequestAndParsesResponse()
    {
        HttpRequestMessage? captured = null;

        var handler = new MockHttpMessageHandler(req =>
        {
            captured = req;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "count": 1,
                      "products": [
                        {
                          "product_name": "Whole Milk",
                          "brands": "Valio",
                          "nutriscore_grade": "b",
                          "categories": "Dairies, Milks",
                          "quantity": "1 L"
                        }
                      ]
                    }
                    """,
                    Encoding.UTF8, "application/json")
            };
        });
        var (provider, client) = CreateProvider(handler);
        using var _ = client;

        var info = await provider.LookupAsync("milk");

        Assert.NotNull(info);
        Assert.Equal("Whole Milk", info!.Name);
        Assert.Equal("Valio", info.Brand);
        Assert.Equal("b", info.Nutriscore);
        Assert.Equal("Dairies, Milks", info.Categories);
        Assert.Equal("1 L", info.Quantity);

        Assert.NotNull(captured);
        Assert.Equal(HttpMethod.Get, captured!.Method);
        Assert.Equal("https", captured.RequestUri!.Scheme);
        Assert.Equal("world.openfoodfacts.org", captured.RequestUri.Host);
        Assert.Equal("/cgi/search.pl", captured.RequestUri.AbsolutePath);

        var query = captured.RequestUri.Query;
        Assert.Contains("search_terms=milk", query);
        Assert.Contains("json=1", query);
        Assert.Contains("fields=product_name", query);
        Assert.Contains(captured.Headers, h => h.Key == "User-Agent");
        Assert.Contains(captured.Headers, h => h.Key == "Accept");
    }

    [Fact]
    public async Task LookupAsync_EncodesSpecialCharactersInQuery()
    {
        HttpRequestMessage? captured = null;
        var handler = new MockHttpMessageHandler(req =>
        {
            captured = req;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{ "products": [ { "product_name": "X" } ] }""",
                    Encoding.UTF8, "application/json")
            };
        });
        var (provider, client) = CreateProvider(handler);
        using var _ = client;

        await provider.LookupAsync("молоко цельное");

        Assert.NotNull(captured);
        // Uri.EscapeDataString превращает пробел в %20, кириллицу — в %D0%BC...
        Assert.Contains("search_terms=%D0%BC%D0%BE%D0%BB%D0%BE%D0%BA%D0%BE%20", captured!.RequestUri!.Query);
    }

    [Fact]
    public async Task LookupAsync_EmptyProducts_ReturnsNull()
    {
        var handler = new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{ "count": 0, "products": [] }""",
                    Encoding.UTF8, "application/json")
            });
        var (provider, client) = CreateProvider(handler);
        using var _ = client;

        var info = await provider.LookupAsync("asdfghjkl-nonexistent");

        Assert.Null(info);
    }

    [Fact]
    public async Task LookupAsync_OptionalFieldsMissing_ReturnsNullsForThem()
    {
        var handler = new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{ "products": [ { "product_name": "Water" } ] }""",
                    Encoding.UTF8, "application/json")
            });
        var (provider, client) = CreateProvider(handler);
        using var _ = client;

        var info = await provider.LookupAsync("water");

        Assert.NotNull(info);
        Assert.Equal("Water", info!.Name);
        Assert.Null(info.Brand);
        Assert.Null(info.Nutriscore);
        Assert.Null(info.Categories);
        Assert.Null(info.Quantity);
    }

    [Fact]
    public async Task LookupAsync_Timeout_ThrowsApiTimeoutException()
    {
        var handler = new MockHttpMessageHandler((_, _) =>
            throw new TaskCanceledException("timeout", new TimeoutException()));

        var (provider, client) = CreateProvider(handler);
        using var _ = client;

        await Assert.ThrowsAsync<ApiTimeoutException>(() => provider.LookupAsync("milk"));
    }

    [Fact]
    public async Task LookupAsync_BadHttpStatus_ThrowsApiStatusException()
    {
        var handler = new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                ReasonPhrase = "Internal Server Error"
            });
        var (provider, client) = CreateProvider(handler);
        using var _ = client;

        var ex = await Assert.ThrowsAsync<ApiStatusException>(() => provider.LookupAsync("milk"));
        Assert.Equal(500, ex.StatusCode);
    }

    [Fact]
    public async Task LookupAsync_NetworkError_ThrowsApiNetworkException()
    {
        var handler = new MockHttpMessageHandler((_, _) =>
            throw new HttpRequestException("connection refused"));

        var (provider, client) = CreateProvider(handler);
        using var _ = client;

        await Assert.ThrowsAsync<ApiNetworkException>(() => provider.LookupAsync("milk"));
    }

    [Fact]
    public async Task LookupAsync_InvalidJson_ThrowsApiInvalidResponseException()
    {
        var handler = new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html>not json</html>", Encoding.UTF8, "text/html")
            });
        var (provider, client) = CreateProvider(handler);
        using var _ = client;

        await Assert.ThrowsAsync<ApiInvalidResponseException>(() => provider.LookupAsync("milk"));
    }

    [Fact]
    public async Task LookupAsync_MissingRequiredField_ThrowsApiInvalidResponseException()
    {
        var handler = new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{ "products": [ { "brands": "X" } ] }""",
                    Encoding.UTF8, "application/json")
            });
        var (provider, client) = CreateProvider(handler);
        using var _ = client;

        await Assert.ThrowsAsync<ApiInvalidResponseException>(() => provider.LookupAsync("milk"));
    }

    [Fact]
    public async Task LookupAsync_EmptyQuery_ThrowsArgumentException()
    {
        var handler = new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK));
        var (provider, client) = CreateProvider(handler);
        using var _ = client;

        await Assert.ThrowsAsync<ArgumentException>(() => provider.LookupAsync("   "));
    }
}