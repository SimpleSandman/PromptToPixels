using PromptToPixels.Api.Tests.Jobs;
using PromptToPixels.Domain.Jobs;

namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>An <see cref="ApiFixture"/> whose hosts use <see cref="ThrowingJobRepository"/> as the job repository.</summary>
/// <remarks>
/// The repository is registered after the API's own registrations, so the handlers resolve it. The context factory stays
/// registered, so the fixture's database guard still runs.
/// </remarks>
public sealed class ThrowingRepositoryApiFixture : ApiFixture
{
    /// <summary>A fixture whose repository throws on every call.</summary>
    public ThrowingRepositoryApiFixture()
        : base(services => services.AddSingleton<IJobRepository, ThrowingJobRepository>(), useKestrel: false)
    {
    }
}
