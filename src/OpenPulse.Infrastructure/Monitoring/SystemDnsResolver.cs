using System.Net;
using OpenPulse.Application.Common.Interfaces;

namespace OpenPulse.Infrastructure.Monitoring;

public sealed class SystemDnsResolver : IDnsResolver
{
    public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken = default)
        => Dns.GetHostAddressesAsync(host, cancellationToken);
}
