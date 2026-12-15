using System.Reflection;

using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Scaffolding;
using Microsoft.Extensions.DependencyInjection;

using PromptToPixels.Data.Scratch;

namespace PromptToPixels.Data.Scaffolding;

/// <summary>
/// Asks EF Core's scaffolding service for the model of the three job tables and returns the generated files in memory.
/// </summary>
/// <remarks>
/// <para>
/// This is the one place that calls the scaffolding service. The <c>scaffold</c> command of the console tool and the
/// tests both go through it, so the files the command writes and the files a test compares them with come from the same
/// code with the same options.
/// </para>
/// <para>
/// The service is built by hand, in the order EF Core's documentation on design-time services gives: the provider's
/// design-time services, found through the <see cref="DesignTimeProviderServicesAttribute"/> on the provider's assembly,
/// then EF Core's own design-time services. The documented step that adds a context's services is left out, because no
/// context exists before the first scaffold.
/// </para>
/// <para>
/// Nothing here writes a file or to the console, and no exception message made here holds a connection string.
/// </para>
/// </remarks>
public static class ModelScaffolder
{
    /// <summary>The class name of the generated context, and so the name of its file.</summary>
    public const string ContextName = "PromptToPixelsDbContext";

    /// <summary>The namespace of the generated context and entity classes.</summary>
    public const string ModelNamespace = "PromptToPixels.Data.Persistence";

    /// <summary>The name of the EF Core provider's assembly, whose design-time services are added.</summary>
    public const string ProviderAssemblyName = "Npgsql.EntityFrameworkCore.PostgreSQL";

    /// <summary>
    /// The tables the model covers, in this order: <c>jobs</c>, <c>job_stages</c>, <c>job_events</c>. The journal table
    /// is not among them: only the schema runner reads it, with its own SQL.
    /// </summary>
    public static IReadOnlyList<string> Tables { get; } = Array.AsReadOnly<string>(["jobs", "job_stages", "job_events"]);

    /// <summary>Scaffolds the model of <see cref="Tables"/> from the database the connection string names.</summary>
    /// <param name="connectionString">A connection string for a database that holds the schema, such as a scratch database.</param>
    /// <returns>
    /// One file for the context and one for each entity class, each with its bare file name and its text as the scaffolder
    /// returned it, sorted by name with an ordinal comparison.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="connectionString"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="connectionString"/> is empty or only white space.</exception>
    /// <exception cref="InvalidOperationException">The provider's assembly names no design-time services.</exception>
    public static IReadOnlyList<GeneratedFile> ScaffoldDatabase(string connectionString)
    {
        // Checked before any service is built.
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        // A new collection on every call, so that two calls share no service.
        ServiceCollection services = new();
        AddProviderDesignTimeServices(services);
        services.AddEntityFrameworkDesignTimeServices();

        ScaffoldedModel model;
        using (ServiceProvider provider = services.BuildServiceProvider())
        {
            IReverseEngineerScaffolder scaffolder = provider.GetRequiredService<IReverseEngineerScaffolder>();

            // Every option this code sets is below. The connection string option, the folders, the root namespace, and
            // the language are left unset, because the files come back in memory and this project's own writer puts them
            // in their folder. SuppressOnConfiguring leaves the OnConfiguring method out of the generated context, and
            // UseDataAnnotations is false so that the mapping is in the context. The tests check that no generated file
            // holds a connection detail or a mapping attribute.
            model = scaffolder.ScaffoldModel(
                connectionString,
                new DatabaseModelFactoryOptions(Tables, []),
                new ModelReverseEngineerOptions(),
                new ModelCodeGenerationOptions
                {
                    ContextName = ContextName,
                    ContextNamespace = ModelNamespace,
                    ModelNamespace = ModelNamespace,
                    SuppressOnConfiguring = true,
                    UseNullableReferenceTypes = true,
                    UseDataAnnotations = false,
                });
        }

        List<GeneratedFile> files = [ToGeneratedFile(model.ContextFile)];
        files.AddRange(model.AdditionalFiles.Select(ToGeneratedFile));
        return Array.AsReadOnly(files.OrderBy(file => file.Name, StringComparer.Ordinal).ToArray());
    }

    /// <summary>
    /// Takes over a scratch database that holds the schema: scaffolds the model from it with
    /// <see cref="ScaffoldDatabase"/>, and drops it before it returns.
    /// </summary>
    /// <param name="database">
    /// A scratch database with the schema. This method disposes it, so the caller does not use the database afterwards.
    /// Its <see cref="ScratchDatabase.Name"/> keeps its value, so the caller can still ask the server for that name.
    /// </param>
    /// <returns>The generated files, as <see cref="ScaffoldDatabase"/> returns them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="database"/> is null.</exception>
    /// <remarks>
    /// <para>
    /// The database is held with <c>await using</c>, so it is dropped also when scaffolding throws. A caller that disposes
    /// it again, such as with an <c>await using</c> of its own, does no harm: a second disposal of a scratch database does
    /// nothing.
    /// </para>
    /// <para>
    /// A caller that created the database can ask the server for its name before and after this call, and so see the
    /// database exist and then be gone. <see cref="ScaffoldAsync"/> is the one caller in the product. There is no
    /// cancellation token, because nothing here can be cancelled.
    /// </para>
    /// </remarks>
    public static async Task<IReadOnlyList<GeneratedFile>> ScaffoldAndDropAsync(ScratchDatabase database)
    {
        // Checked before anything else, so a null argument scaffolds nothing and drops nothing.
        ArgumentNullException.ThrowIfNull(database);

        // The block disposes the database when it ends, also when ScaffoldDatabase throws, so the database is dropped
        // before this method returns.
        await using (database.ConfigureAwait(false))
        {
            return ScaffoldDatabase(database.ConnectionString);
        }
    }

    /// <summary>
    /// Creates a scratch database with the schema, hands it to <see cref="ScaffoldAndDropAsync"/>, which scaffolds the
    /// model from it and drops it, and reports the files with the database's name.
    /// </summary>
    /// <param name="serverConnectionString">
    /// A connection string for the server that names an existing database other than a scratch database. The user it
    /// names must be allowed to create databases.
    /// </param>
    /// <param name="appliedAt">The time recorded in the scratch database's journal for every script.</param>
    /// <param name="cancellationToken">Cancels creating the database and applying the scripts.</param>
    /// <returns>
    /// The generated files, as <see cref="ScaffoldDatabase"/> returns them, and the name of the scratch database, which
    /// is dropped by the time the task completes.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="serverConnectionString"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="serverConnectionString"/> is empty or only white space. Nothing is created.
    /// </exception>
    /// <remarks>
    /// <see cref="ScaffoldAndDropAsync"/> drops the scratch database, also when scaffolding throws. The database the
    /// server connection string names is only connected to, to create and drop the scratch database.
    /// </remarks>
    public static async Task<ModelScaffoldResult> ScaffoldAsync(
        string serverConnectionString,
        DateTimeOffset appliedAt,
        CancellationToken cancellationToken)
    {
        // CreateWithSchemaAsync checks the connection string before anything is created.
        ScratchDatabase database = await ScratchDatabase
            .CreateWithSchemaAsync(serverConnectionString, appliedAt, cancellationToken)
            .ConfigureAwait(false);

        // The name is kept before the handover, because ScaffoldAndDropAsync takes over the database and drops it.
        string name = database.Name;
        IReadOnlyList<GeneratedFile> files = await ScaffoldAndDropAsync(database).ConfigureAwait(false);
        return new ModelScaffoldResult(files, name);
    }

    // Adds the provider's design-time services in the four documented moves: load the provider's assembly by name, read
    // the attribute that names its design-time services type, get that type, and let a new instance of it add its
    // services.
    private static void AddProviderDesignTimeServices(IServiceCollection services)
    {
        Assembly providerAssembly = Assembly.Load(new AssemblyName(ProviderAssemblyName));
        DesignTimeProviderServicesAttribute? marker =
            providerAssembly.GetCustomAttribute<DesignTimeProviderServicesAttribute>();
        if (marker is null)
        {
            // The message names the assembly only, never a connection string.
            throw new InvalidOperationException(
                "The assembly " + ProviderAssemblyName + " names no design-time services.");
        }

        Type servicesType = providerAssembly.GetType(marker.TypeName, throwOnError: true)!;
        IDesignTimeServices providerServices = (IDesignTimeServices)Activator.CreateInstance(servicesType)!;
        providerServices.ConfigureDesignTimeServices(services);
    }

    // Turns one file of the scaffolder's result into Data's own type: the bare file name, and the text unchanged.
    private static GeneratedFile ToGeneratedFile(ScaffoldedFile file)
    {
        return new GeneratedFile(Path.GetFileName(file.Path), file.Code);
    }
}
