using System;

namespace OuraPayment;

/// <summary>Raised for every non-2xx API response and transport failure.</summary>
public class OuraException : Exception
{
    public string Code { get; }

    /// <summary>HTTP status, or 0 for connection errors.</summary>
    public int Status { get; }

    public object? Details { get; }
    public string? RequestId { get; }

    public OuraException(string code, string message, int status, object? details = null, string? requestId = null)
        : base(message)
    {
        Code = code;
        Status = status;
        Details = details;
        RequestId = requestId;
    }
}
