namespace Sunnah.Domain.Common;

/// <summary>A broken invariant: a bug in our own code, never an expected business outcome.</summary>
public class DomainException(string message) : Exception(message);
