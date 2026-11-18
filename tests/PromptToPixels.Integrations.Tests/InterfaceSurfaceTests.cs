using System.Reflection;

using PromptToPixels.Integrations.ComfyUi;
using PromptToPixels.Integrations.Gpu;
using PromptToPixels.Integrations.LmStudio;

using Xunit;

namespace PromptToPixels.Integrations.Tests;

/// <summary>
/// Tests that each test-seam interface matches its class: the class implements it, and the class's public instance
/// methods are exactly the interface's methods.
/// </summary>
/// <remarks>
/// Interview angle: keeping a seam honest. An interface extracted for testing drifts when someone adds a public method to
/// the class and forgets the interface. Code written against the interface then can't reach the new method, and a fake
/// built from the interface no longer stands in for the real thing. Comparing the two method sets by reflection makes
/// that drift a failing test instead of a surprise in the next task. The class sits at the project root because it
/// covers three folders.
/// </remarks>
public class InterfaceSurfaceTests
{
    // One method as "ReturnType Name(ParameterType, ...)", built from each Type's own text, so two methods match only when
    // the return type, the name, and the parameter types all match.
    private static string Describe(MethodInfo method)
    {
        IEnumerable<Type> parameterTypes = method.GetParameters().Select(parameter => parameter.ParameterType);
        return $"{method.ReturnType} {method.Name}({string.Join(", ", parameterTypes)})";
    }

    // Proves the class implements the interface, and that the public instance methods the class declares and the methods
    // the interface declares are the same set. DeclaredOnly limits the class side to the methods the class declares
    // itself. Neither list is filtered further, so nothing the reflection call returns is skipped.
    [Theory]
    [InlineData(typeof(IComfyUiClient), typeof(ComfyUiClient))]
    [InlineData(typeof(ILmStudioController), typeof(LmStudioController))]
    [InlineData(typeof(IGpuMemoryReader), typeof(GpuMemoryReader))]
    public void Interface_MatchesPublicMethodsOfClass(Type interfaceType, Type classType)
    {
        Assert.True(interfaceType.IsAssignableFrom(classType), $"{classType.Name} does not implement {interfaceType.Name}.");

        IEnumerable<string> classMethods = classType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(Describe)
            .Order(StringComparer.Ordinal);
        IEnumerable<string> interfaceMethods = interfaceType
            .GetMethods()
            .Select(Describe)
            .Order(StringComparer.Ordinal);

        Assert.Equal(interfaceMethods, classMethods);
    }
}
