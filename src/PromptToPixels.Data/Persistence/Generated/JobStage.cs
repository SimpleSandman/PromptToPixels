using System;
using System.Collections.Generic;

namespace PromptToPixels.Data.Persistence;

public partial class JobStage
{
    public Guid JobId { get; set; }

    public string StageType { get; set; } = null!;

    public int Sequence { get; set; }

    public string Status { get; set; } = null!;

    public int AttemptCount { get; set; }

    public string? LastError { get; set; }

    public string? OutOfScopeReason { get; set; }

    public DateTime? StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string? Engine { get; set; }

    public string? EngineVersion { get; set; }

    public string? ModelName { get; set; }

    public string? Input { get; set; }

    public string? Output { get; set; }

    public string? Metrics { get; set; }

    public virtual Job Job { get; set; } = null!;

    public virtual ICollection<JobEvent> JobEvents { get; set; } = new List<JobEvent>();
}
