using System.Collections.ObjectModel;
using System.Reflection;

using PromptToPixels.Domain.Jobs;
using PromptToPixels.TestSupport.Jobs;

using Xunit;

using static PromptToPixels.TestSupport.Jobs.JobTestData;

namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// Tests the public surface of Job and JobStage by reflection: no public setter, no public constructor, no public
/// method on JobStage, read-only collections, and exactly the listed public members.
/// </summary>
/// <remarks>
/// Interview angle: encapsulation that a test can see. The rules of the job hold only if no code can change a job or a
/// stage except through the job's methods. These checks turn that design into failing tests, so a later public setter,
/// a stray public method, or an exposed List is caught at once instead of in review.
/// </remarks>
public class JobSurfaceTests
{
    private const BindingFlags DeclaredPublic =
        BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    // Proves no public property has a public set or init accessor, so a caller can only read the values. The list must
    // not be empty, so the check cannot pass by finding nothing.
    [Theory]
    [InlineData(typeof(Job))]
    [InlineData(typeof(JobStage))]
    public void PublicProperties_HaveNoPublicSetter(Type type)
    {
        PropertyInfo[] properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);

        Assert.NotEmpty(properties);
        Assert.All(properties, static property => Assert.Null(property.GetSetMethod()));
    }

    // Proves neither type has a public constructor, so a job comes only from Create or Restore and a stage only from the
    // job.
    [Theory]
    [InlineData(typeof(Job))]
    [InlineData(typeof(JobStage))]
    public void Type_HasNoPublicConstructor(Type type)
    {
        Assert.Empty(type.GetConstructors(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static));
    }

    // Proves JobStage declares no public method besides its property getters, so every change to a stage goes through
    // the job.
    [Fact]
    public void JobStage_DeclaresNoPublicMethodBesidesGetters()
    {
        string[] getterNames = GetterNames(typeof(JobStage));
        string[] otherMethods =
        [
            .. typeof(JobStage).GetMethods(DeclaredPublic)
                .Select(static method => method.Name)
                .Where(name => !getterNames.Contains(name)),
        ];

        Assert.NotEmpty(getterNames);
        Assert.Empty(otherMethods);
    }

    // Proves Stages is a ReadOnlyCollection, so a caller cannot cast it back to the job's own list and change it.
    [Fact]
    public void Stages_IsReadOnlyCollection()
    {
        Assert.IsType<ReadOnlyCollection<JobStage>>(NewJob().Stages);
    }

    // Proves PendingEvents is a ReadOnlyCollection, for the same reason.
    [Fact]
    public void PendingEvents_IsReadOnlyCollection()
    {
        Assert.IsType<ReadOnlyCollection<JobEvent>>(Arrange(JobScenario.RefineRunning).PendingEvents);
    }

    // Proves each type declares exactly the public members its design lists and no others. Getters are left out because
    // their properties are listed. Anything else (a method, a field, a constructor, an overload) shows up by kind and
    // name and fails the comparison.
    [Theory]
    [InlineData(typeof(Job))]
    [InlineData(typeof(JobStage))]
    public void PublicMembers_AreExactlyTheListedOnes(Type type)
    {
        string[] getterNames = GetterNames(type);
        string[] actual =
        [
            .. type.GetMembers(DeclaredPublic)
                .Where(member => !(member is MethodInfo && getterNames.Contains(member.Name)))
                .Select(Describe)
                .Order(StringComparer.Ordinal),
        ];

        Assert.Equal(ExpectedMembers(type).Order(StringComparer.Ordinal), actual);
    }

    // The names of the public getters a type declares.
    private static string[] GetterNames(Type type)
    {
        return
        [
            .. type.GetProperties(DeclaredPublic)
                .Select(static property => property.GetMethod?.Name)
                .OfType<string>(),
        ];
    }

    // One member as "kind name", so two members match only when both the kind and the name match.
    private static string Describe(MemberInfo member)
    {
        return member switch
        {
            PropertyInfo property => $"property {property.Name}",
            MethodInfo { IsStatic: true } method => $"static method {method.Name}",
            MethodInfo method => $"method {method.Name}",
            _ => $"{member.MemberType} {member.Name}",
        };
    }

    // The public members each type is designed to have, written out by hand. An unknown type throws.
    private static string[] ExpectedMembers(Type type)
    {
        if (type == typeof(Job))
        {
            return
            [
                "property Id",
                "property Status",
                "property OriginalPrompt",
                "property Seed",
                "property WorkflowName",
                "property RequestedBy",
                "property CreatedAt",
                "property CompletedAt",
                "property ConcurrencyToken",
                "property Stages",
                "property PendingEvents",
                "property NextStage",
                "static method Create",
                "static method Restore",
                "method StartStage",
                "method SucceedStage",
                "method FailStage",
                "method FlagStage",
                "method SkipStage",
                "method MarkSaved",
            ];
        }

        if (type == typeof(JobStage))
        {
            return
            [
                "property Type",
                "property Sequence",
                "property Status",
                "property AttemptCount",
                "property LastError",
                "property OutOfScopeReason",
                "property StartedAt",
                "property CompletedAt",
            ];
        }

        throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown type.");
    }
}
