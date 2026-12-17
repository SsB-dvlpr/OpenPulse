namespace OpenPulse.Application.Common.Exceptions;

public sealed class UnauthorizedException(string message) : Exception(message);

public sealed class NotFoundException(string message) : Exception(message);

public sealed class ConflictException(string message) : Exception(message);
