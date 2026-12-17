using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using OpenPulse.Application.Common.Exceptions;
using OpenPulse.Application.Common.Interfaces;

namespace OpenPulse.Api.Services;

/// <summary>
/// Extracts the authenticated user's UUID strictly from the verified JWT `sub` claim.
/// </summary>
public sealed class CurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    public Guid? UserId
    {
        get
        {
            var principal = httpContextAccessor.HttpContext?.User;
            if (principal?.Identity?.IsAuthenticated != true)
            {
                return null;
            }

            var rawSub = principal.FindFirstValue(JwtRegisteredClaimNames.Sub)
                ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);

            return Guid.TryParse(rawSub, out var parsed) ? parsed : null;
        }
    }

    public bool IsAuthenticated => UserId.HasValue;

    public Guid GetRequiredUserId()
        => UserId ?? throw new UnauthorizedException("Authentication is required to access this resource.");
}
