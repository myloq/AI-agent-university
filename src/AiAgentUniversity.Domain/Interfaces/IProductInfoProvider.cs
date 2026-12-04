using AiAgentUniversity.Domain.Models;

namespace AiAgentUniversity.Domain.Interfaces;

public interface IProductInfoProvider
{
    Task<ProductInfo?> LookupAsync(string query, CancellationToken ct = default);
}
