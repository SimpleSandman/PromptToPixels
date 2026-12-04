using System;
using System.Collections.Generic;

namespace PromptToPixels.Data.Persistence;

public partial class JobEvent
{
    public long Id { get; set; }

    public Guid JobId { get; set; }

    public string? StageType { get; set; }

    public string FromStatus { get; set; } = null!;

    public string ToStatus { get; set; } = null!;

    public DateTime OccurredAt { get; set; }

    public string Message { get; set; } = null!;

    public virtual Job Job { get; set; } = null!;

    public virtual JobStage? JobStage { get; set; }
}
