namespace PromptToPixels.Solution.Tests.References;

/// <summary>What one project under src may reference, and which of its files may name its adapter.</summary>
/// <param name="Name">The project's name, which is its file name without the extension.</param>
/// <param name="Side">
/// The project's place in the reference rule: core, adapter, host, or tool. It is there for the reader, and no test
/// compares it.
/// </param>
/// <param name="References">The names of the projects it references. The project file has to hold exactly these.</param>
/// <param name="AllowsPackages">False when the project may reference no package.</param>
/// <param name="AdapterNamespace">The namespace of the adapter that the project uses, or null when it uses none.</param>
/// <param name="WiringFiles">
/// The files that may name the adapter's namespace in code, each as a path from the project's folder with forward slashes.
/// Null means that every file of the project may.
/// </param>
public sealed record ProjectRule(
    string Name,
    string Side,
    IReadOnlyList<string> References,
    bool AllowsPackages,
    string? AdapterNamespace,
    IReadOnlyList<string>? WiringFiles);

/// <summary>What one project file says: the projects and the packages it references.</summary>
/// <param name="ProjectNames">The names of the projects it references.</param>
/// <param name="PackageIds">The ids of the packages it references.</param>
public sealed record ProjectFileFacts(IReadOnlyList<string> ProjectNames, IReadOnlyList<string> PackageIds);

/// <summary>The reference rule of this repository as data: one row for each project under src.</summary>
/// <remarks>
/// Rule 17 in CLAUDE.md points to this table. A test compares it with the project files for equality, so a reference that
/// a project file gains or loses fails until the table says the same, and so does a new project. A new row or a new
/// reference needs a decision of the user.
/// </remarks>
public static class ReferenceTable
{
    /// <summary>The rows, one for each project under src.</summary>
    public static IReadOnlyList<ProjectRule> Rows { get; } =
    [
        // The core. It references no project and no package.
        new("PromptToPixels.Domain", "core", [], false, null, null),

        // The adapter for PostgreSQL.
        new("PromptToPixels.Data", "adapter", ["PromptToPixels.Domain"], true, null, null),

        // The HTTP host. Only its entry point wires the adapter in, and every other file works with the Domain types.
        new(
            "PromptToPixels.Api",
            "host",
            ["PromptToPixels.Data", "PromptToPixels.Domain"],
            true,
            "PromptToPixels.Data",
            ["Program.cs"]),

        // The console for the schema scripts and the generated model.
        new("PromptToPixels.SchemaTool", "tool", ["PromptToPixels.Data"], true, "PromptToPixels.Data", null),

        // The adapter for the external systems.
        new("PromptToPixels.Integrations", "adapter", [], true, null, null),

        // The measurement harness.
        new(
            "PromptToPixels.Harness",
            "tool",
            ["PromptToPixels.Integrations"],
            true,
            "PromptToPixels.Integrations",
            null),
    ];
}
