using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Sunnah.Infrastructure;

/// <summary>Network failures adapters turn into <c>Result</c> errors instead of letting them escape.</summary>
internal static class Transient
{
    public static bool Is(Exception e, CancellationToken ct) =>
        e is HttpRequestException or TimeoutRejectedException or BrokenCircuitException
        || (e is OperationCanceledException && !ct.IsCancellationRequested);

    public static string Truncate(string? value, int max = 500) =>
        value is null ? string.Empty : value.Length <= max ? value : value[..max] + "…";
}
