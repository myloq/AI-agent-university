using System.Text;
using AiAgentUniversity.App.Cli;
using AiAgentUniversity.Data.Configuration;
using AiAgentUniversity.Data.Providers;
using AiAgentUniversity.Data.Storage;
using AiAgentUniversity.Domain.Interfaces;
using AiAgentUniversity.Domain.Services;

Console.OutputEncoding = Encoding.UTF8;

var dataPath = Path.Combine(Environment.CurrentDirectory, "data.json");

IStorage storage = new JsonStorage(dataPath);
var service = new ProductService(storage);

// Open Food Facts (ЛР 4)
using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
IProductInfoProvider productInfoProvider = new OpenFoodFactsProductInfoProvider(httpClient);

// LLM Chat Completions (ЛР 5)
var llmConfig = LlmEnvironmentConfig.TryLoad();
Func<IChatCompletionClient?> chatClientFactory;
if (llmConfig is null)
{
    chatClientFactory = () => null;
}
else
{
    var (baseUrl, model, apiKey) = llmConfig;
    var llmHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
    chatClientFactory = () => new OpenAiCompatibleChatClient(llmHttp, baseUrl, model, apiKey);
}

var processor = new CommandProcessor(service, productInfoProvider, chatClientFactory);
var ui = new ConsoleUI();

ui.PrintWelcome(dataPath);

while (true)
{
    Console.Write("> ");
    var line = Console.ReadLine();
    if (line is null) { ui.PrintResult(CommandResult.Exit("До свидания!")); break; }
    if (string.IsNullOrWhiteSpace(line)) continue;

    var command = CommandParser.Parse(line);
    var result = await processor.ExecuteAsync(command);
    ui.PrintResult(result);
    if (result.ShouldExit) break;
}
