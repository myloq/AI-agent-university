using System.Globalization;
using AiAgentUniversity.Domain.Exceptions;
using AiAgentUniversity.Domain.Interfaces;
using AiAgentUniversity.Domain.Services;

namespace AiAgentUniversity.App.Cli;

public class CommandProcessor
{
    private static readonly string[] DateFormats = { "yyyy-MM-dd", "dd.MM.yyyy", "dd/MM/yyyy" };
    private readonly ProductService _service;
    private readonly IProductInfoProvider _productInfoProvider;
    private readonly Func<IChatCompletionClient?> _chatClientFactory;

    private ChatSession? _chatSession;

    public CommandProcessor(
        ProductService service,
        IProductInfoProvider productInfoProvider,
        Func<IChatCompletionClient?>? chatClientFactory = null)
    {
        _service = service;
        _productInfoProvider = productInfoProvider;
        _chatClientFactory = chatClientFactory ?? (() => null);
    }

    public async Task<CommandResult> ExecuteAsync(ParsedCommand cmd)
    {
        if (_chatSession is not null)
            return await HandleChatInputAsync(cmd).ConfigureAwait(false);

        try
        {
            return cmd.Name switch
            {
                "" => CommandResult.Ok(),
                "help" => Help(),
                "exit" or "quit" => CommandResult.Exit("Завершение работы. До свидания!"),
                "add" => Add(cmd.Args),
                "list" => List(),
                "expiring" => Expiring(cmd.Args),
                "category" => Category(cmd.Args),
                "find" => Find(cmd.Args),
                "consume" => Consume(cmd.Args),
                "lookup" => await LookupAsync(cmd.Args).ConfigureAwait(false),
                "chat" => EnterChat(cmd.Args),
                _ => CommandResult.Error($"неизвестная команда «{cmd.Name}». Введите `help`."),
            };
        }
        catch (Exception ex)
        {
            return CommandResult.Error($"непредвиденная ошибка: {ex.Message}");
        }
    }

    private static CommandResult Help() => CommandResult.Ok(
        "Доступные команды:",
        "  add <название> <кол-во> <ед> <категория> <дата>  — добавить продукт",
        "  list                                             — показать все запасы",
        "  expiring <дни>                                   — что истекает в ближайшие N дней",
        "  category <категория>                             — продукты выбранной категории",
        "  find <подстрока>                                 — поиск по названию",
        "  consume <id> <кол-во>                            — списать",
        "  lookup <название>                                — найти продукт во внешнем справочнике Open Food Facts",
        "  chat                                             — режим диалога с языковой моделью (/clear — очистить историю, /exit — выход)",
        "  help                                             — эта справка",
        "  exit | quit                                      — завершить работу");

    private CommandResult Add(IReadOnlyList<string> args)
    {
        if (args.Count != 5) return CommandResult.Error("использование: add <название> <кол-во> <ед> <категория> <дата>");
        if (!TryParseQuantity(args[1], out var qty) || qty <= 0) return CommandResult.Error($"некорректное количество: «{args[1]}».");
        if (!DateTime.TryParseExact(args[4], DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiry)) return CommandResult.Error($"некорректная дата: «{args[4]}».");

        var product = _service.Add(args[0], qty, args[2], args[3], expiry);
        return CommandResult.Ok($"Добавлено: #{product.Id} «{product.Name}» — {product.Quantity} {product.Unit}, срок: {product.ExpiryDate:dd.MM.yyyy}.");
    }

    private CommandResult List()
    {
        var items = _service.All();
        if (items.Count == 0) return CommandResult.Ok("Запасы пусты.");
        var lines = new List<string> { "Текущие запасы:" };
        foreach (var p in items.OrderBy(p => p.ExpiryDate))
            lines.Add($"  #{p.Id} «{p.Name}» — {p.Quantity} {p.Unit}, категория: {p.Category}, срок: {p.ExpiryDate:dd.MM.yyyy} ({DescribeDays(p.DaysLeft())})");
        return CommandResult.Ok(lines.ToArray());
    }

    private CommandResult Expiring(IReadOnlyList<string> args)
    {
        if (args.Count != 1) return CommandResult.Error("использование: expiring <дни>");
        if (!int.TryParse(args[0], out var days) || days < 0) return CommandResult.Error($"некорректное число дней: «{args[0]}».");

        var items = _service.ExpiringWithin(days);
        if (items.Count == 0) return CommandResult.Ok($"В ближайшие {days} дн. ничего не истекает.");

        var lines = new List<string> { $"Истекает в ближайшие {days} дн.:" };
        foreach (var p in items) lines.Add($"  #{p.Id} «{p.Name}» — {p.Quantity} {p.Unit} ({DescribeDays(p.DaysLeft())})");
        return CommandResult.Ok(lines.ToArray());
    }

    private CommandResult Category(IReadOnlyList<string> args)
    {
        if (args.Count != 1) return CommandResult.Error("использование: category <категория>");
        var items = _service.ByCategory(args[0]);
        if (items.Count == 0) return CommandResult.Ok($"В категории «{args[0]}» продуктов нет.");
        var lines = new List<string> { $"Продукты в категории «{args[0]}»:" };
        foreach (var p in items) lines.Add($"  #{p.Id} «{p.Name}» — {p.Quantity} {p.Unit}");
        return CommandResult.Ok(lines.ToArray());
    }

    private CommandResult Find(IReadOnlyList<string> args)
    {
        if (args.Count != 1) return CommandResult.Error("использование: find <подстрока>");
        var items = _service.Search(args[0]);
        if (items.Count == 0) return CommandResult.Ok($"По запросу «{args[0]}» ничего не найдено.");
        var lines = new List<string> { $"Найдено по запросу «{args[0]}»:" };
        foreach (var p in items) lines.Add($"  #{p.Id} «{p.Name}» — {p.Quantity} {p.Unit}");
        return CommandResult.Ok(lines.ToArray());
    }

    private CommandResult Consume(IReadOnlyList<string> args)
    {
        if (args.Count != 2) return CommandResult.Error("использование: consume <id> <кол-во>");
        if (!int.TryParse(args[0], out var id) || id <= 0) return CommandResult.Error($"некорректный id: «{args[0]}».");
        if (!TryParseQuantity(args[1], out var amount) || amount <= 0) return CommandResult.Error($"некорректное количество: «{args[1]}».");

        if (!_service.Consume(id, amount, out var message)) return CommandResult.Error(message);
        return CommandResult.Ok(message);
    }

    private async Task<CommandResult> LookupAsync(IReadOnlyList<string> args)
    {
        var query = string.Join(' ', args).Trim();
        if (string.IsNullOrWhiteSpace(query))
            return CommandResult.Error("использование: lookup <название>");

        try
        {
            var info = await _productInfoProvider.LookupAsync(query).ConfigureAwait(false);

            if (info is null)
                return CommandResult.Ok($"По запросу «{query}» ничего не найдено во внешнем справочнике.");

            var brand = string.IsNullOrWhiteSpace(info.Brand) ? "—" : info.Brand;
            var nutriscore = string.IsNullOrWhiteSpace(info.Nutriscore)
                             || info.Nutriscore.Equals("unknown", StringComparison.OrdinalIgnoreCase)
                                 ? "—"
                                 : info.Nutriscore.ToUpperInvariant();
            var category = string.IsNullOrWhiteSpace(info.Categories) ? "—" : info.Categories;
            var quantity = string.IsNullOrWhiteSpace(info.Quantity) ? "—" : info.Quantity;

            return CommandResult.Ok(
                $"Найдено: «{info.Name}» — бренд: {brand}, категория: {category}, " +
                $"Nutri-Score: {nutriscore}, объём/вес: {quantity}.");
        }
        catch (ApiTimeoutException)
        {
            return CommandResult.Error("превышено время ожидания ответа от API. Попробуйте позже.");
        }
        catch (ApiNetworkException ex)
        {
            return CommandResult.Error($"сетевая ошибка: {ex.Message}");
        }
        catch (ApiStatusException ex)
        {
            return CommandResult.Error($"{ex.Message} Попробуйте позже.");
        }
        catch (ApiInvalidResponseException ex)
        {
            return CommandResult.Error($"некорректный ответ API: {ex.Message}");
        }
    }

    private CommandResult EnterChat(IReadOnlyList<string> args)
    {
        if (args.Count != 0) return CommandResult.Error("использование: chat");

        IChatCompletionClient? client;
        try { client = _chatClientFactory(); }
        catch (LlmConfigurationException ex) { return CommandResult.Error(ex.Message); }

        if (client is null)
            return CommandResult.Error(
                "чат недоступен: не заданы переменные окружения LLM_BASE_URL, LLM_MODEL, LLM_API_KEY.");

        _chatSession = new ChatSession(client);
        return CommandResult.Ok(
            "Чат запущен. Введите /clear для очистки истории или /exit для выхода. " +
            "В режиме чата основные команды агента недоступны.");
    }

    private async Task<CommandResult> HandleChatInputAsync(ParsedCommand cmd)
    {
        var raw = cmd.RawLine;
        if (string.IsNullOrWhiteSpace(raw)) return CommandResult.Ok();

        var trimmed = raw.Trim();
        if (trimmed.Equals("/exit", StringComparison.OrdinalIgnoreCase))
        {
            _chatSession = null;
            return CommandResult.Ok("Выход из чата. Возврат к основным командам.");
        }
        if (trimmed.Equals("/clear", StringComparison.OrdinalIgnoreCase))
        {
            _chatSession!.Clear();
            return CommandResult.Ok("История чата очищена.");
        }
        if (trimmed.StartsWith('/'))
            return CommandResult.Error($"неизвестная команда чата «{trimmed}». Доступны: /clear, /exit.");

        try
        {
            var reply = await _chatSession!.SendAsync(raw).ConfigureAwait(false);
            return CommandResult.Ok(reply);
        }
        catch (LlmTimeoutException)
        {
            return CommandResult.Error("превышено время ожидания ответа от LLM. Попробуйте позже.");
        }
        catch (LlmNetworkException ex)
        {
            return CommandResult.Error($"сетевая ошибка: {ex.Message}");
        }
        catch (LlmStatusException ex)
        {
            return CommandResult.Error($"{ex.Message} Попробуйте позже.");
        }
        catch (LlmInvalidResponseException ex)
        {
            return CommandResult.Error($"некорректный ответ LLM: {ex.Message}");
        }
        catch (LlmEmptyResponseException ex)
        {
            return CommandResult.Error(ex.Message);
        }
    }

    private static bool TryParseQuantity(string raw, out decimal value)
    {
        var normalized = raw.Replace(',', '.');
        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private static string DescribeDays(int days) => days switch
    {
        < 0 => "просрочено",
        0 => "истекает сегодня",
        1 => "истекает завтра",
        _ => $"осталось {days} дн.",
    };
}
