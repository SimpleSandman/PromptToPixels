using System.Reflection;
using System.Text;

namespace PromptToPixels.Data.Schema;

/// <summary>Reads the schema scripts embedded in this assembly.</summary>
/// <remarks>
/// The project file embeds every <c>.sql</c> file of <c>Schema/Scripts</c> under its file name, so the scripts travel
/// with the assembly into the tests and the console. This class checks nothing about them: the runner checks the list.
/// </remarks>
public static class EmbeddedSchemaScripts
{
    /// <summary>Returns one script for each embedded resource whose name ends with <c>.sql</c>.</summary>
    /// <returns>
    /// The scripts, each with the resource name as its name and the resource read as UTF-8 text, ordered by name with
    /// an ordinal comparison.
    /// </returns>
    public static IReadOnlyList<SchemaScript> Load()
    {
        Assembly assembly = typeof(EmbeddedSchemaScripts).Assembly;
        List<SchemaScript> scripts = [];
        foreach (string name in assembly.GetManifestResourceNames())
        {
            if (!name.EndsWith(".sql", StringComparison.Ordinal))
            {
                continue;
            }

            // The name comes from this assembly's own list of resources, so the stream is expected to exist.
            using Stream stream = assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException("The embedded resource " + name + " could not be opened.");
            using StreamReader reader = new(stream, Encoding.UTF8);
            scripts.Add(new SchemaScript(name, reader.ReadToEnd()));
        }

        return scripts.OrderBy(script => script.Name, StringComparer.Ordinal).ToArray();
    }
}
