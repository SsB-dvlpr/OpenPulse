namespace OpenPulse.Application.Common.Security;

/// <summary>
/// Thrown when an outbound HTTP probe attempts to connect to a blocked IP address or host
/// (e.g., loopback, private network, link-local, or cloud metadata endpoint).
/// </summary>
public sealed class SsrfViolationException(string message) : Exception(message);
