using System.Reflection;
using OpenPulse.Domain;

namespace OpenPulse.Application;

/// <summary>
/// Marker type representing the OpenPulse.Application assembly.
/// Application services, DTOs, and validators will be introduced in Stage 3+.
/// </summary>
public static class ApplicationAssembly
{
    public static Assembly Assembly => typeof(ApplicationAssembly).Assembly;

    public static string ReferencedDomainAssembly => DomainAssembly.Name;
}
