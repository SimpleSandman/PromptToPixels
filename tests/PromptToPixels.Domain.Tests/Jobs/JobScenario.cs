namespace PromptToPixels.Domain.Tests.Jobs;

/// <summary>
/// A named starting state that <see cref="JobTestData.Arrange(JobScenario)"/> builds through the job's own methods, so
/// a theory row can name the state it starts from.
/// </summary>
/// <remarks>
/// Public because public test methods take it as a parameter. Every scenario starts from
/// <see cref="JobTestData.NewJob"/>, and <c>At(n)</c> is n seconds after the creation time.
/// </remarks>
public enum JobScenario
{
    /// <summary>A new job: queued, every stage pending, no entries.</summary>
    New,

    /// <summary>Refine started at <c>At(1)</c>.</summary>
    RefineRunning,

    /// <summary>Refine started at <c>At(1)</c> and succeeded at <c>At(2)</c>.</summary>
    RefineSucceeded,

    /// <summary>Refine skipped at <c>At(1)</c> without an attempt.</summary>
    RefineSkipped,

    /// <summary>Refine succeeded as above, then Generate started at <c>At(3)</c>.</summary>
    GenerateRunning,

    /// <summary>As <see cref="GenerateRunning"/>, then Generate succeeded at <c>At(4)</c>.</summary>
    GenerateSucceeded,

    /// <summary>As <see cref="GenerateSucceeded"/>, then Caption started at <c>At(5)</c>.</summary>
    CaptionRunning,
}
