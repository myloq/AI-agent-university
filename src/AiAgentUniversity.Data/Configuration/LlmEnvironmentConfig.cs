namespace AiAgentUniversity.Data.Configuration;

public sealed record LlmEnvironmentConfig(string BaseUrl, string Model, string ApiKey)
{
    public const string BaseUrlEnv = "LLM_BASE_URL";
    public const string ModelEnv = "LLM_MODEL";
    public const string ApiKeyEnv = "LLM_API_KEY";

    public static LlmEnvironmentConfig? TryLoad(Func<string, string?>? lookup = null)
    {
        lookup ??= Environment.GetEnvironmentVariable;
        var b = lookup(BaseUrlEnv);
        var m = lookup(ModelEnv);
        var k = lookup(ApiKeyEnv);
        if (string.IsNullOrWhiteSpace(b) || string.IsNullOrWhiteSpace(m) || string.IsNullOrWhiteSpace(k))
            return null;
        return new LlmEnvironmentConfig(b, m, k);
    }
}
