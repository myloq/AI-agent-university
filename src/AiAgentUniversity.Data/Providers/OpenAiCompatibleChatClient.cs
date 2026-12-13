using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AiAgentUniversity.Domain.Exceptions;
using AiAgentUniversity.Domain.Interfaces;
using AiAgentUniversity.Domain.Models;

namespace AiAgentUniversity.Data.Providers;

public sealed class OpenAiCompatibleChatClient : IChatCompletionClient
{
    private const string UserAgent = "AiAgentUniversity/1.0";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _httpClient;
    private readonly string _endpoint;
    private readonly string _model;
    private readonly string _apiKey;

    public OpenAiCompatibleChatClient(HttpClient httpClient, string baseUrl, string model, string apiKey)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) throw new ArgumentException("Пустой BaseUrl.", nameof(baseUrl));
        if (string.IsNullOrWhiteSpace(model)) throw new ArgumentException("Пустая модель.", nameof(model));
        if (string.IsNullOrWhiteSpace(apiKey)) throw new ArgumentException("Пустой API-ключ.", nameof(apiKey));

        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _endpoint = baseUrl.TrimEnd('/') + "/chat/completions";
        _model = model;
        _apiKey = apiKey;
    }

    public async Task<string> CompleteAsync(
        IReadOnlyList<ChatMessage> messages, CancellationToken ct = default)
    {
        if (messages is null || messages.Count == 0)
            throw new ArgumentException("Список сообщений пуст.", nameof(messages));

        var payload = new RequestPayload
        {
            Model = _model,
            Messages = messages.Select(m => new MessageDto { Role = m.Role, Content = m.Content }).ToList(),
        };
        var json = JsonSerializer.Serialize(payload, JsonOptions);

        using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {_apiKey}");
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        request.Headers.TryAddWithoutValidation("Accept", "application/json");

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
        {
            throw new LlmTimeoutException("Превышено время ожидания ответа от LLM.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new LlmNetworkException($"Сетевая ошибка при обращении к LLM: {ex.Message}", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new LlmStatusException((int)response.StatusCode, response.ReasonPhrase ?? string.Empty);

            string raw;
            try
            {
                raw = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex)
            {
                throw new LlmTimeoutException("Превышено время ожидания при чтении ответа LLM.", ex);
            }

            ResponsePayload? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize<ResponsePayload>(raw);
            }
            catch (JsonException ex)
            {
                throw new LlmInvalidResponseException("Ответ LLM не является корректным JSON.", ex);
            }

            var content = parsed?.Choices?.FirstOrDefault()?.Message?.Content;
            if (string.IsNullOrWhiteSpace(content))
                throw new LlmEmptyResponseException("LLM вернул пустой или непригодный для вывода ответ.");

            return content;
        }
    }

    private sealed class RequestPayload
    {
        [JsonPropertyName("model")] public string Model { get; set; } = string.Empty;
        [JsonPropertyName("messages")] public List<MessageDto> Messages { get; set; } = new();
    }

    private sealed class MessageDto
    {
        [JsonPropertyName("role")] public string Role { get; set; } = string.Empty;
        [JsonPropertyName("content")] public string Content { get; set; } = string.Empty;
    }

    private sealed class ResponsePayload
    {
        [JsonPropertyName("choices")] public List<ChoiceDto>? Choices { get; set; }
    }

    private sealed class ChoiceDto
    {
        [JsonPropertyName("message")] public MessageDto? Message { get; set; }
    }
}
