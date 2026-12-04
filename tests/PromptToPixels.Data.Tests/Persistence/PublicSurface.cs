using System.Reflection;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Lists the assemblies that an assembly's public surface names: the assemblies a caller must be able to load to use
/// every public and protected member of it.
/// </summary>
/// <remarks>
/// For each exported type, the walk takes its direct base type and every interface it implements, and, of the members
/// the type declares itself, each public, protected, or protected internal constructor, method, property, field, and
/// event: their return, parameter, property, index, field, and event handler types. Inherited members are left out,
/// because they belong to the surface of the assembly that declares them. Each type is unwrapped: an array, by-reference,
/// or pointer type to its element type, and a generic type to its definition and each type argument. A generic
/// parameter names no assembly and is skipped.
/// </remarks>
public static class PublicSurface
{
    // Every member a type declares itself, of any visibility. The visibility filter below keeps public and protected.
    private const BindingFlags Declared =
        BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>Returns the simple names of the assemblies the public surface names.</summary>
    /// <param name="assembly">The assembly whose exported types are walked.</param>
    /// <returns>The distinct simple names, sorted with an ordinal comparison.</returns>
    public static IReadOnlyList<string> AssemblyNames(Assembly assembly)
    {
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (Type type in assembly.GetExportedTypes())
        {
            foreach (Type named in NamedTypes(type))
            {
                AddAssemblies(named, names);
            }
        }

        return names.Order(StringComparer.Ordinal).ToArray();
    }

    // The types one exported type names in its public and protected signatures, before unwrapping.
    private static IEnumerable<Type> NamedTypes(Type type)
    {
        if (type.BaseType is not null)
        {
            yield return type.BaseType;
        }

        foreach (Type implemented in type.GetInterfaces())
        {
            yield return implemented;
        }

        foreach (ConstructorInfo constructor in type.GetConstructors(Declared).Where(IsVisible))
        {
            foreach (ParameterInfo parameter in constructor.GetParameters())
            {
                yield return parameter.ParameterType;
            }
        }

        foreach (MethodInfo method in type.GetMethods(Declared).Where(IsVisible))
        {
            yield return method.ReturnType;
            foreach (ParameterInfo parameter in method.GetParameters())
            {
                yield return parameter.ParameterType;
            }
        }

        foreach (PropertyInfo property in type.GetProperties(Declared))
        {
            if (property.GetAccessors(nonPublic: true).Any(IsVisible))
            {
                yield return property.PropertyType;
                foreach (ParameterInfo parameter in property.GetIndexParameters())
                {
                    yield return parameter.ParameterType;
                }
            }
        }

        foreach (FieldInfo field in type.GetFields(Declared))
        {
            if (field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly)
            {
                yield return field.FieldType;
            }
        }

        foreach (EventInfo declaredEvent in type.GetEvents(Declared))
        {
            if (declaredEvent.AddMethod is { } add && IsVisible(add) && declaredEvent.EventHandlerType is { } handler)
            {
                yield return handler;
            }
        }
    }

    // Public, protected, or protected internal: visible to code in another assembly. Private protected is not.
    private static bool IsVisible(MethodBase member)
    {
        return member.IsPublic || member.IsFamily || member.IsFamilyOrAssembly;
    }

    // Adds the assembly of a type, after unwrapping it, to the set.
    private static void AddAssemblies(Type type, HashSet<string> names)
    {
        if (type.HasElementType)
        {
            AddAssemblies(type.GetElementType()!, names);
            return;
        }

        if (type.IsGenericParameter)
        {
            return;
        }

        if (type.IsGenericType)
        {
            names.Add(type.GetGenericTypeDefinition().Assembly.GetName().Name!);
            foreach (Type argument in type.GetGenericArguments())
            {
                AddAssemblies(argument, names);
            }

            return;
        }

        names.Add(type.Assembly.GetName().Name!);
    }
}
