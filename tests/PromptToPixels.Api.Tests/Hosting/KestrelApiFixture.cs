namespace PromptToPixels.Api.Tests.Hosting;

/// <summary>
/// An <see cref="ApiFixture"/> whose hosts run on Kestrel at the loopback address, on a port the system picks, so the
/// server's own request limits apply.
/// </summary>
/// <remarks>The API sets its body limit on Kestrel's options, so the body limit tests run on Kestrel itself.</remarks>
public sealed class KestrelApiFixture : ApiFixture
{
    /// <summary>A fixture with the API's own services, on Kestrel.</summary>
    public KestrelApiFixture()
        : base(configureServices: null, useKestrel: true)
    {
    }
}
