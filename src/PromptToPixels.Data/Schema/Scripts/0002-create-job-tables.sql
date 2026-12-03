-- The three job tables. A column with a fixed list of values is text with a CHECK constraint, and
-- the values are stored in lower case. Every time is timestamptz with no default, because every
-- time comes from the application. The database checks shape only. Business limits, such as the
-- longest prompt and the number of attempts, are checked by the application.
--
-- No foreign key names a delete action. So a delete of a row that other rows point to is refused,
-- and rows are removed in the order job_events, job_stages, jobs.

CREATE TABLE jobs (
    -- Made by the application, never by the database.
    id uuid NOT NULL,
    status text NOT NULL,
    -- What the client sent.
    original_prompt text NOT NULL,
    seed bigint NOT NULL,
    -- The name of a workflow template. The list of names is kept by the application.
    workflow_name text NOT NULL,
    requested_by text,
    created_at timestamptz NOT NULL,
    completed_at timestamptz,
    updated_at timestamptz NOT NULL,
    CONSTRAINT pk_jobs PRIMARY KEY (id),
    CONSTRAINT ck_jobs_status CHECK (status IN ('queued', 'running', 'succeeded', 'failed', 'cancelled')),
    CONSTRAINT ck_jobs_seed CHECK (seed >= 0)
);

CREATE TABLE job_stages (
    job_id uuid NOT NULL,
    stage_type text NOT NULL,
    -- The position of the stage in its job. The stage type fixes it.
    sequence integer NOT NULL,
    status text NOT NULL,
    attempt_count integer NOT NULL,
    last_error text,
    -- Set only on a stage that was flagged as out of scope, and such a stage is failed.
    out_of_scope_reason text,
    started_at timestamptz,
    completed_at timestamptz,
    -- The six columns below say what ran the stage, what went in, and what came out.
    engine text,
    engine_version text,
    model_name text,
    input jsonb,
    output jsonb,
    metrics jsonb,
    CONSTRAINT pk_job_stages PRIMARY KEY (job_id, stage_type),
    CONSTRAINT uq_job_stages_job_id_sequence UNIQUE (job_id, sequence),
    CONSTRAINT fk_job_stages_jobs FOREIGN KEY (job_id) REFERENCES jobs (id),
    CONSTRAINT ck_job_stages_stage_type CHECK (stage_type IN ('refine', 'generate', 'caption')),
    -- A stage type outside the list is left to the check above, so a row breaks one check only.
    CONSTRAINT ck_job_stages_sequence CHECK (
        sequence = CASE stage_type WHEN 'refine' THEN 1 WHEN 'generate' THEN 2 WHEN 'caption' THEN 3 ELSE sequence END
    ),
    CONSTRAINT ck_job_stages_status CHECK (status IN ('pending', 'running', 'succeeded', 'failed', 'skipped')),
    CONSTRAINT ck_job_stages_attempt_count CHECK (attempt_count >= 0),
    CONSTRAINT ck_job_stages_out_of_scope_reason CHECK (out_of_scope_reason IN ('content_rating', 'real_person')),
    CONSTRAINT ck_job_stages_reason_needs_failed CHECK (out_of_scope_reason IS NULL OR status = 'failed')
);

CREATE TABLE job_events (
    -- Given by the database from a sequence. An insert never supplies it.
    id bigint GENERATED ALWAYS AS IDENTITY,
    job_id uuid NOT NULL,
    -- Empty for an entry about the job itself. Otherwise the stage the entry is about.
    stage_type text,
    from_status text NOT NULL,
    to_status text NOT NULL,
    occurred_at timestamptz NOT NULL,
    message text NOT NULL,
    CONSTRAINT pk_job_events PRIMARY KEY (id),
    CONSTRAINT fk_job_events_jobs FOREIGN KEY (job_id) REFERENCES jobs (id),
    -- A row with an empty stage_type is not checked against this key.
    CONSTRAINT fk_job_events_job_stages FOREIGN KEY (job_id, stage_type) REFERENCES job_stages (job_id, stage_type),
    CONSTRAINT ck_job_events_stage_type CHECK (stage_type IN ('refine', 'generate', 'caption')),
    -- An entry about the job holds job statuses, and an entry about a stage holds stage statuses.
    CONSTRAINT ck_job_events_statuses CHECK (
        (stage_type IS NULL
            AND from_status IN ('queued', 'running', 'succeeded', 'failed', 'cancelled')
            AND to_status IN ('queued', 'running', 'succeeded', 'failed', 'cancelled'))
        OR (stage_type IS NOT NULL
            AND from_status IN ('pending', 'running', 'succeeded', 'failed', 'skipped')
            AND to_status IN ('pending', 'running', 'succeeded', 'failed', 'skipped'))
    )
);
