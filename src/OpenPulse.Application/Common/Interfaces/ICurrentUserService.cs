namespace OpenPulse.Application.Common.Interfaces;

/// <summary>
/// Resolves the authenticated acting user solely from the verified JWT claims.
/// </summary>
public interface ICurrentUserService
{
    Guid? UserId { get; }
    bool IsAuthenticated { get; }
    Guid GetRequiredUserId();
}
