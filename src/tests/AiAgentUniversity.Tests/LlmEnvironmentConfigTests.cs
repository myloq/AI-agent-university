using AiAgentUniversity.Data.Configuration;

namespace AiAgentUniversity.Tests;

public class LlmEnvironmentConfigTests
{
    [Fact]
    public void TryLoad_AllSet_ReturnsConfig()
    {
        var dict = new Dictionary<string, string?>
        {
            ["LLM_BASE_URL"] = "https://openrouter.ai/api/v1",
            ["LLM_MODEL"] = "meta-llama/llama-3.1-8b-instruct:free",
            ["LLM_API_KEY"] = "sk-test",
        };
        var cfg = LlmEnvironmentConfig.TryLoad(k => dict.GetValueOrDefault(k));

        Assert.NotNull(cfg);
        Assert.Equal("https://openrouter.ai/api/v1", cfg!.BaseUrl);
        Assert.Equal("meta-llama/llama-3.1-8b-instruct:free", cfg.Model);
        Assert.Equal("sk-test", cfg.ApiKey);
    }

    [Theory]
    [InlineData("LLM_BASE_URL")]
    [InlineData("LLM_MODEL")]
    [InlineData("LLM_API_KEY")]
    public void TryLoad_MissingOne_ReturnsNull(string missing)
    {
        var dict = new Dictionary<string, string?>
        {
            ["LLM_BASE_URL"] = "https://x",
            ["LLM_MODEL"] = "m",
            ["LLM_API_KEY"] = "k",
        };
        dict[missing] = null;

        Assert.Null(LlmEnvironmentConfig.TryLoad(k => dict.GetValueOrDefault(k)));
    }
}
