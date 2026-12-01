namespace PromptToPixels.Data.Tests.RepoFiles;

/// <summary>One <c>NAME=value</c> line of an env template, with the name and the value each trimmed.</summary>
/// <param name="Name">The variable name.</param>
/// <param name="Value">The value. Empty when nothing follows the equals sign.</param>
/// <remarks>A record, so tests can compare whole lists of entries. The template it comes from holds no secret.</remarks>
public sealed record EnvEntry(string Name, string Value);
