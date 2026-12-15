using OpenPulse.Application;
using OpenPulse.Domain;

namespace OpenPulse.UnitTests;

public sealed class ArchitectureSmokeTests
{
    [Fact]
    public void DomainAssembly_ShouldHaveZeroExternalOrOuterLayerDependencies()
    {
        var domainAssembly = typeof(DomainAssembly).Assembly;
        var referencedNames = domainAssembly
            .GetReferencedAssemblies()
            .Select(assembly => assembly.Name)
            .Where(name => name is not null)
            .ToArray();

        Assert.Equal("OpenPulse.Domain", DomainAssembly.Name);
        Assert.DoesNotContain(referencedNames, name => name!.StartsWith("OpenPulse.", StringComparison.Ordinal));
        Assert.DoesNotContain(referencedNames, name => name!.StartsWith("Npgsql", StringComparison.Ordinal));
        Assert.DoesNotContain(referencedNames, name => name!.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assert.DoesNotContain(referencedNames, name => name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplicationAssembly_ShouldDependOnlyOnDomainLayer()
    {
        var applicationAssembly = typeof(ApplicationAssembly).Assembly;
        var referencedNames = applicationAssembly
            .GetReferencedAssemblies()
            .Select(assembly => assembly.Name)
            .Where(name => name is not null)
            .ToArray();

        Assert.Equal("OpenPulse.Domain", ApplicationAssembly.ReferencedDomainAssembly);
        Assert.Contains("OpenPulse.Domain", referencedNames);
        Assert.DoesNotContain("OpenPulse.Infrastructure", referencedNames);
        Assert.DoesNotContain("OpenPulse.Api", referencedNames);
        Assert.DoesNotContain("OpenPulse.Worker", referencedNames);
    }
}
