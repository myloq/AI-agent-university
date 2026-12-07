namespace AiAgentUniversity.Domain.Models;

public sealed record ProductInfo(
    string Name,
    string? Brand,
    string? Nutriscore,
    string? Categories,
    string? Quantity);
