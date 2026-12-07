namespace AiAgentUniversity.Domain.Exceptions;

public class ApiException : Exception
{
    public ApiException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class ApiTimeoutException : ApiException
{
    public ApiTimeoutException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class ApiNetworkException : ApiException
{
    public ApiNetworkException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class ApiStatusException : ApiException
{
    public int StatusCode { get; }

    public ApiStatusException(int statusCode, string reason)
        : base($"API вернул HTTP {statusCode}" +
               (string.IsNullOrWhiteSpace(reason) ? "." : $" ({reason})."))
        => StatusCode = statusCode;
}

public sealed class ApiInvalidResponseException : ApiException
{
    public ApiInvalidResponseException(string message, Exception? inner = null) : base(message, inner) { }
}
