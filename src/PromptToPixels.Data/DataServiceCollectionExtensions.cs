using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using PromptToPixels.Data.Jobs;
using PromptToPixels.Domain.Jobs;

using PromptToPixelsDbContext = PromptToPixels.Data.Persistence.PromptToPixelsDbContext;

namespace PromptToPixels.Data;

/// <summary>
/// Registers the job store with a service collection: the context factory on one connection string, the clock, and the
/// job repository.
/// </summary>
/// <remarks>
/// <para>
/// This is the one place that says how an application gets an <see cref="IJobRepository"/>. A host calls it once, with
/// the connection string it read from its own configuration, so this project reads no configuration itself.
/// </para>
/// <para>
/// The repository is a singleton. It keeps no state between calls: each call asks the factory for a context of its own
/// and disposes it, so one instance can serve every request. The context factory is registered with
/// <c>AddDbContextFactory</c>, which registers it as a singleton by default.
/// </para>
/// </remarks>
public static class DataServiceCollectionExtensions
{
    /// <summary>Registers the context factory, the clock, and <see cref="JobRepository"/> as <see cref="IJobRepository"/>.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="connectionString">The connection string of the database that holds the job tables.</param>
    /// <returns><paramref name="services"/>, so that calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="connectionString"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="connectionString"/> is empty or only white space. No message holds the value.
    /// </exception>
    public static IServiceCollection AddJobStore(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The check names the parameter and never the value, which can hold a password.
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        // UseNpgsql and nothing else. The repository begins its transactions by hand, so no retrying execution strategy
        // is turned on here (see "Known limits" in the README of this project).
        services.AddDbContextFactory<PromptToPixelsDbContext>(options => options.UseNpgsql(connectionString));

        // A host or a test that registered a clock first keeps its own. Otherwise the repository reads the system clock.
        services.TryAddSingleton(TimeProvider.System);

        // One instance for the whole application: the repository makes a context of its own for each call.
        services.AddSingleton<IJobRepository, JobRepository>();

        return services;
    }
}
