using Microsoft.Extensions.Time.Testing;

using PromptToPixels.Api.Seeds;
using PromptToPixels.Api.Tests.Seeds;

namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>An <see cref="ApiFixture"/> whose hosts use a fake clock and a <see cref="FixedSeedSource"/>.</summary>
/// <remarks>
/// Both are registered after the API's own registrations, so the handlers and the repository resolve them. The test
/// class reads them back from this fixture to know the expected time and seed, and the seed source's call count.
/// </remarks>
public sealed class FixedClockAndSeedApiFixture : ApiFixture
{
    /// <summary>The fake clock's time: 2026-12-01T08:30:00Z plus 1,234,567 ticks, so it has a seventh decimal digit.</summary>
    public static readonly DateTimeOffset ClockTime = new DateTimeOffset(2026, 12, 1, 8, 30, 0, TimeSpan.Zero).AddTicks(1_234_567);

    /// <summary>The value the seed source returns.</summary>
    public const long SeedValue = 4_242_424_242L;

    /// <summary>A fixture with a new fake clock at <see cref="ClockTime"/> and a new seed source of <see cref="SeedValue"/>.</summary>
    public FixedClockAndSeedApiFixture()
        : this(new FakeTimeProvider(ClockTime), new FixedSeedSource(SeedValue))
    {
    }

    // Registers the two given instances for every host of this fixture.
    private FixedClockAndSeedApiFixture(FakeTimeProvider clock, FixedSeedSource seeds)
        : base(
            services =>
            {
                services.AddSingleton<TimeProvider>(clock);
                services.AddSingleton<ISeedSource>(seeds);
            },
            useKestrel: false)
    {
        Clock = clock;
        Seeds = seeds;
    }

    /// <summary>The fake clock the hosts use.</summary>
    public FakeTimeProvider Clock { get; }

    /// <summary>The seed source the hosts use.</summary>
    public FixedSeedSource Seeds { get; }
}
