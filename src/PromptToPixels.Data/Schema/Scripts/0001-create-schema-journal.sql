-- The journal of applied schema scripts. The script runner in PromptToPixels.Data reads it and
-- writes it. This script holds only this table, so a database with no journal is a database where
-- no schema script has been applied.
--
-- A merged schema script is never edited, renamed, or moved. A change is a new script with the next
-- number. No script skips an object that is already there, so each statement fails when the
-- database is not in the state the script expects.

CREATE TABLE schema_journal (
    -- The file name of the script, such as 0001-create-schema-journal.sql.
    script_name text NOT NULL,
    -- The time the caller gave for the run that applied the script, in UTC.
    applied_at timestamptz NOT NULL,
    -- The SHA-256 of the script text as 64 lower-case hexadecimal digits. The runner compares it
    -- on every later run, so a changed script is found.
    sha256 text NOT NULL,
    CONSTRAINT pk_schema_journal PRIMARY KEY (script_name),
    CONSTRAINT ck_schema_journal_sha256 CHECK (sha256 ~ '^[0123456789abcdef]{64}$')
);
