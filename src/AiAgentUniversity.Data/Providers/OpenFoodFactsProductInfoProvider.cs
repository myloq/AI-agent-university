using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using AiAgentUniversity.Domain.Exceptions;
using AiAgentUniversity.Domain.Interfaces;
using AiAgentUniversity.Domain.Models;

namespace AiAgentUniversity.Data.Providers;

public sealed class OpenFoodFactsProductInfoProvider : IProductInfoProvider
{
    private const string BaseUrl = "https://world.openfoodfacts.org/cgi/search.pl";
    private const string UserAgent = "AiAgentUniversity/1.0 (educational project; contact: student@example.com)";

    private readonly HttpClient _httpClient;

    public OpenFoodFactsProductInfoProvider(HttpClient httpClient)
        => _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

    public async Task<ProductInfo?> LookupAsync(string query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            throw new ArgumentException("Поисковый запрос не должен быть пустым.", nameof(query));

        var url = $"{BaseUrl}?search_terms={Uri.EscapeDataString(query.Trim())}" +
                  "&search_simple=1&action=process&json=1&page_size=1" +
                  "&fields=product_name,brands,nutriscore_grade,categories,quantity";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        request.Headers.TryAddWithoutValidation("Accept", "application/json");

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (ex is not TaskCanceledException || ct.IsCancellationRequested == false)
        {
            // HttpClient.Timeout истекает => TaskCanceledException (подтип OperationCanceledException)
            throw new ApiTimeoutException("Превышено время ожидания ответа от API.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new ApiNetworkException($"Сетевая ошибка при обращении к API: {ex.Message}", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new ApiStatusException(
                    (int)response.StatusCode,
                    response.ReasonPhrase ?? string.Empty);
            }

            string raw;
            try
            {
                raw = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex)
            {
                throw new ApiTimeoutException("Превышено время ожидания при чтении ответа API.", ex);
            }

            SearchResponse? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize<SearchResponse>(
                    raw, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (JsonException ex)
            {
                throw new ApiInvalidResponseException(
                    "Ответ API не является корректным JSON.", ex);
            }

            if (parsed?.Products is null || parsed.Products.Count == 0)
                return null; // «ничего не найдено» — не ошибка

            var dto = parsed.Products[0];

            if (string.IsNullOrWhiteSpace(dto.ProductName))
                throw new ApiInvalidResponseException(
                    "В ответе API отсутствует обязательное поле product_name.");

            return new ProductInfo(
                dto.ProductName!,
                NullIfEmpty(dto.Brands),
                NullIfEmpty(dto.NutriscoreGrade),
                NullIfEmpty(dto.Categories),
                NullIfEmpty(dto.Quantity));
        }
    }

    private static string? NullIfEmpty(string? s)
        => string.IsNullOrWhiteSpace(s) ? null : s;

    private sealed class SearchResponse
    {
        [JsonPropertyName("products")]
        public List<ProductDto>? Products { get; set; }
    }

    private sealed class ProductDto
    {
        [JsonPropertyName("product_name")]     public string? ProductName { get; set; }
        [JsonPropertyName("brands")]           public string? Brands { get; set; }
        [JsonPropertyName("nutriscore_grade")] public string? NutriscoreGrade { get; set; }
        [JsonPropertyName("categories")]       public string? Categories { get; set; }
        [JsonPropertyName("quantity")]         public string? Quantity { get; set; }
    }
}