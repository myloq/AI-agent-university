namespace AiAgentUniversity.App.Cli;

public record ParsedCommand(string Name, IReadOnlyList<string> Args, string RawLine = "");
