#Requires -Version 5.1
<#
.SYNOPSIS
    Fails if any project folder in this repository has no README.md.

.DESCRIPTION
    A project folder is any folder that holds a .csproj file. Rule 9 in CLAUDE.md says each one has
    a developer README.md, written with the project-readme skill. This script checks only that the
    file exists. It cannot tell whether the README is accurate; code review does that.

    The solution-check skill runs it after the build and the tests. The CI pipeline will call it later, so
    the result is carried by the exit code and plain text output. It never prompts and needs no
    arguments.

    Exit codes:
        0  Every project folder has a README.md. Prints how many folders were checked.
        1  At least one project folder has no README.md. Prints each one, relative to the repo root.
        2  The check could not run: git was not found, or "git ls-files" failed (for example,
           because the script is not inside a git repository).

    Runs on Windows PowerShell 5.1 and PowerShell 7. The file is ASCII only, so 5.1 reads it
    correctly without a byte order mark.

.EXAMPLE
    From the repository root, in Windows PowerShell 5.1:
        powershell -NoProfile -File scripts/check-readmes.ps1

    The same call in PowerShell 7:
        pwsh -NoProfile -File scripts/check-readmes.ps1
#>

# Strict mode turns typos in variable names into errors instead of silent nulls.
# Version 3.0 is the newest level available on both 5.1 and 7.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

# The script lives in <repo>/scripts, so the repo root is its parent folder. Deriving it from the
# script's own location means the answer is the same whatever the current directory is.
$repoRoot = Split-Path -Parent $PSScriptRoot

# Why git ls-files instead of Get-ChildItem -Recurse:
# - --cached lists tracked and staged files, and --others adds new files that are not added yet,
#   so a brand-new project is checked before its first commit.
# - --exclude-standard drops anything .gitignore excludes, so bin/, obj/, and .vs/ are skipped
#   without a second, hand-kept list of folders to ignore.
# - In a git pathspec the * wildcard also matches "/", so '*.csproj' finds files at any depth.
# Paths come back relative to the repo root with forward slashes. Limit: git quotes paths that
# contain non-ASCII characters, and this script does not decode them. Project folder names here
# are ASCII.
try {
    $csprojPaths = @(& git -C $repoRoot ls-files --cached --others --exclude-standard -- '*.csproj')
}
catch {
    # Reached when git is not installed or not on PATH.
    Write-Output "README check could not run: $($_.Exception.Message)"
    exit 2
}

# Without this check, a failed git call would return no paths, look like "zero projects", and pass.
# Exit code 2 keeps "the check is broken" apart from "a README is missing" (exit code 1).
if ($LASTEXITCODE -ne 0) {
    Write-Output "README check could not run: git ls-files exited with code $LASTEXITCODE."
    exit 2
}

# Map each .csproj path to its folder by cutting at the last "/". A .csproj at the repo root has no
# "/", so it maps to "." (the root folder). Sort-Object -Unique keeps one entry per folder, in case
# a folder ever holds more than one .csproj.
$projectFolders = @(
    $csprojPaths |
        ForEach-Object {
            $lastSlash = $_.LastIndexOf('/')
            if ($lastSlash -lt 0) { '.' } else { $_.Substring(0, $lastSlash) }
        } |
        Sort-Object -Unique
)

# -PathType Leaf requires a file, so a folder that happens to be named README.md does not count.
# Limit: Windows paths are not case sensitive, so a file named readme.md also passes on Windows.
$missing = @(
    $projectFolders |
        Where-Object {
            $readmePath = Join-Path (Join-Path $repoRoot $_) 'README.md'
            -not (Test-Path -LiteralPath $readmePath -PathType Leaf)
        }
)

# The exit code is the result. The solution-check skill and the future CI step act on it, not on the text:
# any non-zero exit fails that step. The text tells a person which folders to fix.
if ($missing.Count -gt 0) {
    Write-Output "Missing README.md in $($missing.Count) of $($projectFolders.Count) project folders:"
    foreach ($folder in $missing) {
        Write-Output "  $folder"
    }
    exit 1
}

Write-Output "All $($projectFolders.Count) project folders have a README.md."
exit 0
