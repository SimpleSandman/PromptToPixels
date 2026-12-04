using PromptToPixels.Data.Scaffolding;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests that the public surface of the Data assembly names no type from EF Core's design package, and, as a control,
/// that the same scan does find EF Core itself.
/// </summary>
/// <remarks>
/// Interview angle: guarding a private dependency. Data references the design package privately, so a project that
/// references Data does not get it. If a public or protected member of Data named one of its types, such a project could
/// not use that member. The scan walks the signatures of every exported type by reflection. The control test shows the
/// scan works: the generated context derives from EF Core's DbContext, so EF Core must be found.
/// </remarks>
public class DataPublicSurfaceTests
{
    // Proves no public or protected signature of the Data assembly names a type from the assembly
    // Microsoft.EntityFrameworkCore.Design.
    [Fact]
    public void PublicSurface_DataAssembly_NamesNoDesignAssembly()
    {
        IReadOnlyList<string> names = PublicSurface.AssemblyNames(typeof(ModelScaffolder).Assembly);

        Assert.DoesNotContain("Microsoft.EntityFrameworkCore.Design", names);
    }

    // Proves the same scan finds the assembly Microsoft.EntityFrameworkCore, which the generated context's base type and
    // entity sets come from, so an empty or broken scan cannot pass the test above.
    [Fact]
    public void PublicSurface_DataAssembly_NamesEntityFrameworkCore()
    {
        IReadOnlyList<string> names = PublicSurface.AssemblyNames(typeof(ModelScaffolder).Assembly);

        Assert.Contains("Microsoft.EntityFrameworkCore", names);
    }
}
