namespace PromptToPixels.Harness.Tests.Benchmark;

/// <summary>
/// What the benchmark test reads from its environment: whether it may run, whether it must fail on purpose, and three
/// texts for the run's JSON file.
/// </summary>
/// <remarks>
/// <see cref="BenchmarkEnvironment.Read"/> builds it. It is a plain record, so the rules that turn environment variables
/// into these values are tested without setting any variable.
/// </remarks>
/// <param name="Enabled">True only on Windows with the opt-in variable at exactly "1".</param>
/// <param name="ForcedFailure">True only with the force-failure variable at exactly "1".</param>
/// <param name="DriverVersion">The video driver text, or "not recorded".</param>
/// <param name="LlmRuntime">The LLM runtime's name, or "not recorded".</param>
/// <param name="LlmRuntimeVersion">The LLM runtime's version, or "not recorded".</param>
public sealed record BenchmarkSettings(
    bool Enabled,
    bool ForcedFailure,
    string DriverVersion,
    string LlmRuntime,
    string LlmRuntimeVersion);
