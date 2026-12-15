using System.Reflection;

namespace OpenPulse.Domain;

/// <summary>
/// Marker type representing the OpenPulse.Domain assembly.
/// Domain entities and business rules will be introduced in Stage 3+.
/// </summary>
public static class DomainAssembly
{
    public static Assembly Assembly => typeof(DomainAssembly).Assembly;

    public static string Name => Assembly.GetName().Name ?? "OpenPulse.Domain";
}
