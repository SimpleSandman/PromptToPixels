namespace PromptToPixels.Domain.Jobs;

/// <summary>
/// The most attempts each stage may make. A stage whose attempt count has reached its limit has no attempts left.
/// </summary>
/// <remarks>
/// Every limit is 2. One more try absorbs a one-off failure, and the worst case stays short on one shared GPU. The number
/// is a first choice, not a measured one.
/// </remarks>
public static class StageAttemptLimits
{
    /// <summary>The attempt limit of the Refine stage.</summary>
    public const int Refine = 2;

    /// <summary>The attempt limit of the Generate stage.</summary>
    public const int Generate = 2;

    /// <summary>The attempt limit of the Caption stage.</summary>
    public const int Caption = 2;

    /// <summary>Returns the attempt limit of a stage.</summary>
    /// <param name="stage">The stage type.</param>
    /// <returns>The constant for <paramref name="stage"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="stage"/> is not one of the three defined stage types. The exception names the parameter.
    /// </exception>
    public static int For(StageType stage)
    {
        // A value outside the enum has no limit of its own. Throwing keeps it from silently getting another stage's.
        return stage switch
        {
            StageType.Refine => Refine,
            StageType.Generate => Generate,
            StageType.Caption => Caption,
            _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "Unknown stage type."),
        };
    }
}
