namespace AiAgentUniversity.Domain.Exceptions;

public class LlmException : Exception
{
    public LlmException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class LlmConfigurationException : LlmException
{
    public LlmConfigurationException(string message) : base(message) { }
}

public sealed class LlmTimeoutException : LlmException
{
    public LlmTimeoutException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class LlmNetworkException : LlmException
{
    public LlmNetworkException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class LlmStatusException : LlmException
{
    public int StatusCode { get; }

    public LlmStatusException(int statusCode, string reason)
        : base($"LLM API вернул HTTP {statusCode}" +
               (string.IsNullOrWhiteSpace(reason) ? "." : $" ({reason})."))
        => StatusCode = statusCode;
}

public sealed class LlmInvalidResponseException : LlmException
{
    public LlmInvalidResponseException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class LlmEmptyResponseException : LlmException
{
    public LlmEmptyResponseException(string message) : base(message) { }
}
