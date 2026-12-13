<#
p2p-task-evidence.ps1 (version 2)

What it is for:
  It prints the facts that the review of a task asks for, as lines that can be pasted as they are. The
  lines hold commit ids, commit subjects, names of files inside the repository, counts, and True or
  False values. They hold no name, no email address, and no local path. The lines are also copied to
  the clipboard, so that a paste holds no console prompt.

What it changes:
  Nothing. It runs read-only git commands, reads the log file of the Linux check, and, in the Branch
  stage, asks the local Postgres container for one count.

The three stages:
  Branch   After the commits on a task branch and after the Linux check, before the merge.
  Main     After the merge and the push.
  History  At any time. It counts the commits, and the lines they add, by Assisted-by trailer.

How to run it (Windows PowerShell 5.1, shown from the repository root):
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts\p2p-task-evidence.ps1 -Stage Branch -Branch my-task-branch -ExpectedCommits 3
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts\p2p-task-evidence.ps1 -Stage Main -ExpectedCount 90
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts\p2p-task-evidence.ps1 -Stage History
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts\p2p-task-evidence.ps1 -Stage History -Tip <commit> -ExpectedCount 52
  The script finds the repository from its own location, so the current folder does not matter.

How the History stage counts:
  A commit message in this repository ends with "Assisted-by: Claude Code" when an agent session wrote
  the change, and with "Assisted-by: Claude (chat)" when the change is text or a script that was written
  in a chat and applied by hand. The stage reads every commit up to the tip, groups the commits by that
  trailer, and adds up the lines that each commit's patch adds, once for all files and once for files
  whose name ends in ".cs". The figures count patches, not the files as they are now: a file that a
  commit moves counts as added again, because renames are not followed, and a line that a later commit
  rewrites counts twice. A binary file has no line count and adds nothing. A merge commit adds nothing
  either, and the stage prints how many there are.

History of this script:
  Version 1 was kept outside the repository and ran at the Branch and Main stages of four tasks in
  December 2026. Version 2 (2026-12-12) lives in scripts, finds the repository from its own location,
  adds the History stage, and no longer prints lines for a person to fill in.

Written for Windows PowerShell 5.1. ASCII only.
#>
param(
    # Which set of lines to print: Branch (before the merge), Main (after the merge and the push), or
    # History (the counts by trailer).
    [Parameter(Mandatory = $true)]
    [ValidateSet('Branch', 'Main', 'History')]
    [string]$Stage,

    # Branch stage: the task branch that should be checked out. Empty means: do not compare.
    [string]$Branch = '',

    # Branch stage: how many commits the task branch should be ahead of main. Zero means: do not compare.
    [int]$ExpectedCommits = 0,

    # Main stage: how many commits main should hold. History stage: how many commits should lead to the
    # tip. Zero means: do not compare.
    [int]$ExpectedCount = 0,

    # History stage: the commit to count up to. A count up to an older commit can be compared with a
    # figure that was recorded when that commit was the newest one.
    [string]$Tip = 'HEAD'
)

Set-StrictMode -Version 2.0
# Continue, not Stop: git writes harmless notes to its error stream, and Stop would turn them into failures.
$ErrorActionPreference = 'Continue'

# Every report line is collected here, printed at the end, and copied to the clipboard.
$report = New-Object 'System.Collections.Generic.List[string]'

# Adds one line to the report.
function Add-Line {
    param([string]$Text)
    $script:report.Add($Text)
}

# Guard: the script has to run from a file, because it finds the repository from the file's own folder.
if ([string]::IsNullOrEmpty($PSScriptRoot)) {
    Write-Host 'Stop: run this script with -File. It finds the repository from its own location.'
    exit 2
}

# The repository root is the folder above the scripts folder. Every git command below names it with -C,
# so the script gives the same lines from any current folder.
$repoRoot = Split-Path -Parent $PSScriptRoot

# Guard: the folder above this script has to be the repository root.
if (-not (Test-Path -LiteralPath (Join-Path $repoRoot 'PromptToPixels.slnx'))) {
    Write-Host 'Stop: PromptToPixels.slnx is not in the folder above this script. Keep the script in the scripts folder of the repository.'
    exit 2
}

# Guard: without git there is nothing to report.
if ($null -eq (Get-Command git -ErrorAction SilentlyContinue)) {
    Write-Host 'Stop: git was not found.'
    exit 2
}

# Runs one read-only git command in the repository and returns its output lines as an array.
# A failed command returns one line that says so, with the exit code and no message text, because a
# message from git can hold a local path.
function Get-GitLines {
    param([string[]]$GitArgs)
    $lines = & git -C $script:repoRoot @GitArgs 2>$null
    if ($LASTEXITCODE -ne 0) {
        return @('<git failed with exit code ' + $LASTEXITCODE + '>')
    }
    if ($null -eq $lines) {
        return @()
    }
    return @($lines)
}

Add-Line ('stage: ' + $Stage)

if ($Stage -eq 'Branch') {
    # 1. The branch that is checked out.
    $current = @(Get-GitLines @('rev-parse', '--abbrev-ref', 'HEAD'))
    $currentName = ''
    if ($current.Count -gt 0) { $currentName = [string]$current[0] }
    Add-Line ('branch: ' + $currentName)
    if ($Branch -ne '') {
        Add-Line ('branch as expected: ' + ($currentName -eq $Branch))
    }

    # 2. The working tree: zero lines means that everything is committed. Each line names a file by its
    #    path inside the repository, so that the list can be compared with the list of files that the
    #    task was meant to change.
    $status = @(Get-GitLines @('status', '--short'))
    Add-Line ('status --short lines: ' + $status.Count)
    foreach ($line in $status) { Add-Line ('  ' + $line) }

    # 3. How many commits the branch is ahead of main.
    $ahead = @(Get-GitLines @('rev-list', '--count', 'main..HEAD'))
    $aheadText = ''
    if ($ahead.Count -gt 0) { $aheadText = [string]$ahead[0] }
    Add-Line ('commits ahead of main: ' + $aheadText)
    if ($ExpectedCommits -gt 0) {
        Add-Line ('commits as expected: ' + ($aheadText -eq [string]$ExpectedCommits))
    }

    # 4. One line per commit, oldest first: short id, subject, and the tool named in its trailer.
    Add-Line 'commits (id, subject, Assisted-by):'
    $log = @(Get-GitLines @('log', '--reverse', '--format=%h %s | %(trailers:key=Assisted-by,valueonly,separator=%x2C)', 'main..HEAD'))
    foreach ($line in $log) { Add-Line ('  ' + $line) }

    # 5. The size of each commit: its id, then its "files changed" line.
    Add-Line 'size of each commit:'
    $sizes = @(Get-GitLines @('log', '--reverse', '--format=%h', '--shortstat', 'main..HEAD'))
    foreach ($line in $sizes) {
        if (([string]$line).Trim() -ne '') { Add-Line ('  ' + ([string]$line).Trim()) }
    }

    # 6. The size of the whole branch against main.
    $total = @(Get-GitLines @('diff', '--shortstat', 'main..HEAD'))
    foreach ($line in $total) { Add-Line ('branch against main: ' + ([string]$line).Trim()) }

    # 7. The generated model folder is written only by the scaffold command, so a task that does not run
    #    that command leaves it untouched. The root README is brought up to date in every task.
    $generated = @(Get-GitLines @('diff', '--name-only', 'main..HEAD', '--', 'src/PromptToPixels.Data/Persistence/Generated'))
    Add-Line ('changed files under Persistence/Generated: ' + $generated.Count)
    $rootReadme = @(Get-GitLines @('diff', '--name-only', 'main..HEAD', '--', 'README.md'))
    Add-Line ('root README changed: ' + ($rootReadme.Count -eq 1))

    # 8. The two tips.
    $head = @(Get-GitLines @('rev-parse', '--short', 'HEAD'))
    $main = @(Get-GitLines @('rev-parse', '--short', 'main'))
    if ($head.Count -gt 0) { Add-Line ('HEAD: ' + $head[0]) }
    if ($main.Count -gt 0) { Add-Line ('main: ' + $main[0]) }

    # 9. The Linux check: the summary lines of its log, and whether the log is newer than the last commit.
    #    A log that is older than the last commit belongs to an earlier state of the branch.
    $logPath = Join-Path (Join-Path (Join-Path $repoRoot 'artifacts') 'linux-check') 'linux-check-output.txt'
    if (Test-Path -LiteralPath $logPath) {
        $summary = @(Select-String -LiteralPath $logPath -Pattern '^\s*(total|failed|succeeded|passed|skipped):\s*\d+')
        if ($summary.Count -eq 0) {
            Add-Line 'Linux check: no summary lines found in the log. Paste the summary by hand.'
        }
        else {
            # The last five matches are the summary of the last test run in the log.
            $first = [Math]::Max(0, $summary.Count - 5)
            for ($i = $first; $i -lt $summary.Count; $i++) {
                Add-Line ('Linux check: ' + $summary[$i].Line.Trim())
            }
        }
        $commitTime = @(Get-GitLines @('log', '-1', '--format=%cI'))
        if ($commitTime.Count -gt 0) {
            $parsed = [DateTimeOffset]::MinValue
            $ok = [DateTimeOffset]::TryParse([string]$commitTime[0], [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$parsed)
            if ($ok) {
                $logTime = (Get-Item -LiteralPath $logPath).LastWriteTimeUtc
                Add-Line ('Linux check log is newer than the last commit: ' + ($logTime -gt $parsed.UtcDateTime))
            }
        }
    }
    else {
        Add-Line 'Linux check: no log file found. Run scripts\check-linux-build.ps1 first.'
    }

    # 10. Scratch databases left on the local server. The count comes from inside the Compose container,
    #     which needs the container to be running. Docker Compose finds its file from the current folder,
    #     so this one command runs with the repository root as the current folder, and the folder is
    #     restored afterwards. A failure prints a line and stops nothing.
    $sql = "select count(*) from pg_database where datname like 'p2p_test_%'"
    $left = $null
    $dockerAnswered = $false
    if ($null -ne (Get-Command docker -ErrorAction SilentlyContinue)) {
        Push-Location -LiteralPath $repoRoot
        try {
            $left = & docker compose exec -T postgres psql -U prompttopixels -d prompttopixels -At -c $sql 2>$null
            $dockerAnswered = ($LASTEXITCODE -eq 0)
        }
        finally {
            Pop-Location
        }
    }
    if ($dockerAnswered -and $null -ne $left) {
        Add-Line ('scratch databases left: ' + ([string](@($left)[0])).Trim())
    }
    else {
        Add-Line 'scratch databases left: not available (is the Compose container running?)'
    }
}
elseif ($Stage -eq 'Main') {
    # Main stage, after the merge and the push.

    # 1. The branch line: it shows the branch and whether it is level with origin.
    $branchLine = @(Get-GitLines @('status', '--short', '--branch'))
    if ($branchLine.Count -gt 0) { Add-Line ('status line: ' + $branchLine[0]) }
    Add-Line ('status --short lines besides the branch line: ' + [Math]::Max(0, $branchLine.Count - 1))

    # 2. The number of commits on main.
    $count = @(Get-GitLines @('rev-list', '--count', 'HEAD'))
    $countText = ''
    if ($count.Count -gt 0) { $countText = [string]$count[0] }
    Add-Line ('commits on HEAD: ' + $countText)
    if ($ExpectedCount -gt 0) {
        Add-Line ('count as expected: ' + ($countText -eq [string]$ExpectedCount))
    }

    # 3. The last four commits, newest first.
    Add-Line 'last four commits:'
    $last = @(Get-GitLines @('log', '--oneline', '-4'))
    foreach ($line in $last) { Add-Line ('  ' + $line) }

    # 4. Whether the pushed tip equals the local tip. This reads the local record of origin, with no network call.
    $head = @(Get-GitLines @('rev-parse', '--short', 'HEAD'))
    $origin = @(Get-GitLines @('rev-parse', '--short', 'origin/main'))
    if ($head.Count -gt 0 -and $origin.Count -gt 0) {
        Add-Line ('HEAD: ' + $head[0])
        Add-Line ('origin/main equals HEAD: ' + ([string]$head[0] -eq [string]$origin[0]))
    }

    # 5. The local branches that are left.
    $branches = @(Get-GitLines @('branch', '--format=%(refname:short)'))
    Add-Line ('local branches: ' + ($branches -join ', '))
}
else {
    # History stage: the commits, and the lines they add, by Assisted-by trailer.

    # 1. The tip, as a short commit id. An unknown tip makes git fail, and then nothing is counted.
    $tipLines = @(Get-GitLines @('rev-parse', '--verify', '--quiet', '--short', ($Tip + '^{commit}')))
    $tipId = ''
    if ($tipLines.Count -gt 0) { $tipId = [string]$tipLines[0] }
    Add-Line ('tip: ' + $tipId)

    if ($tipId -eq '' -or $tipId.StartsWith('<')) {
        Add-Line 'History: the tip is not a commit in this repository. Nothing was counted.'
    }
    else {
        # 2. How many commits lead to the tip, counted by git itself. The rows below are counted from
        #    another command, and step 5 compares the two.
        $count = @(Get-GitLines @('rev-list', '--count', $tipId))
        $countText = ''
        if ($count.Count -gt 0) { $countText = [string]$count[0] }
        Add-Line ('commits to the tip: ' + $countText)
        if ($ExpectedCount -gt 0) {
            Add-Line ('count as expected: ' + ($countText -eq [string]$ExpectedCount))
        }

        # 3. Merge commits. The log below shows no changed lines for a merge, so a number above zero here
        #    means that the line counts leave those commits out.
        $merges = @(Get-GitLines @('rev-list', '--count', '--merges', $tipId))
        $mergeText = ''
        if ($merges.Count -gt 0) { $mergeText = [string]$merges[0] }
        Add-Line ('merge commits to the tip: ' + $mergeText)

        # 4. One log over every commit. For each commit git prints one line that starts with TRAILER: and
        #    holds the value of its Assisted-by trailer, or nothing, and then one line for each changed
        #    file: added lines, a tab, removed lines, a tab, and the path.
        #    --no-renames counts a moved file as removed and added, and log.showRoot=true makes the first
        #    commit show its files as added. --no-ext-diff and --no-textconv keep git from handing a file
        #    to another program.
        $logArgs = @(
            '-c', 'log.showRoot=true', 'log', '--no-renames', '--no-ext-diff', '--no-textconv', '--numstat',
            '--format=TRAILER:%(trailers:key=Assisted-by,valueonly,separator=%x2C)', $tipId)
        $log = @(Get-GitLines $logArgs)

        if ($log.Count -gt 0 -and ([string]$log[0]).StartsWith('<git failed')) {
            Add-Line ('History: the log could not be read. ' + [string]$log[0])
        }
        else {
            $noTrailer = '(no trailer)'
            $commitsBy = @{}      # trailer value -> number of commits
            $linesBy = @{}        # trailer value -> added lines in all files
            $csLinesBy = @{}      # trailer value -> added lines in files whose name ends in .cs
            $currentKey = $null   # the trailer value of the commit whose file lines are being read
            $binaryFiles = 0      # file lines with "-" in place of a count
            $unreadLines = 0      # lines that fit neither shape, which should stay at zero

            foreach ($raw in $log) {
                $line = [string]$raw

                # A commit line. It opens a new commit and names its group.
                if ($line.StartsWith('TRAILER:')) {
                    $currentKey = $line.Substring(8).Trim()
                    if ($currentKey -eq '') { $currentKey = $noTrailer }
                    if (-not $commitsBy.ContainsKey($currentKey)) {
                        $commitsBy[$currentKey] = 0
                        $linesBy[$currentKey] = 0
                        $csLinesBy[$currentKey] = 0
                    }
                    $commitsBy[$currentKey] = $commitsBy[$currentKey] + 1
                    continue
                }

                # git puts an empty line between a commit line and its file lines.
                if ($line.Trim() -eq '') { continue }

                # A file line: added, removed, path, with tabs between them.
                $parts = $line.Split([char]9)
                if ($parts.Count -lt 3 -or $null -eq $currentKey) {
                    $unreadLines = $unreadLines + 1
                    continue
                }
                if ($parts[0] -eq '-') {
                    $binaryFiles = $binaryFiles + 1
                    continue
                }
                $added = 0
                if (-not [int]::TryParse($parts[0], [ref]$added)) {
                    $unreadLines = $unreadLines + 1
                    continue
                }
                $linesBy[$currentKey] = $linesBy[$currentKey] + $added

                # git puts a path with unusual characters in double quotes, so a closing quote is cut
                # before the ending is compared.
                $path = ([string]$parts[$parts.Count - 1]).TrimEnd('"')
                if ($path.EndsWith('.cs', [System.StringComparison]::OrdinalIgnoreCase)) {
                    $csLinesBy[$currentKey] = $csLinesBy[$currentKey] + $added
                }
            }

            # 5. The rows: the two trailers this repository uses, then any other value, then the commits
            #    with no trailer, then the sum. A trailer that no commit carries still gets a row of zeros.
            $known = @('Claude Code', 'Claude (chat)')
            $keys = New-Object 'System.Collections.Generic.List[string]'
            foreach ($key in $known) { $keys.Add($key) }
            foreach ($key in ($commitsBy.Keys | Sort-Object)) {
                if (($known -notcontains $key) -and ($key -ne $noTrailer)) { $keys.Add([string]$key) }
            }
            $keys.Add($noTrailer)

            $allCommits = 0
            $allLines = 0
            $allCsLines = 0
            Add-Line 'by trailer (trailer | commits | added lines | added lines in .cs files):'
            foreach ($key in $keys) {
                $c = 0
                $l = 0
                $s = 0
                if ($commitsBy.ContainsKey($key)) {
                    $c = $commitsBy[$key]
                    $l = $linesBy[$key]
                    $s = $csLinesBy[$key]
                }
                Add-Line ('  ' + $key + ' | ' + $c + ' | ' + $l + ' | ' + $s)
                $allCommits = $allCommits + $c
                $allLines = $allLines + $l
                $allCsLines = $allCsLines + $s
            }
            Add-Line ('  all | ' + $allCommits + ' | ' + $allLines + ' | ' + $allCsLines)

            # The control: the commits in the rows have to equal the count that git gave in step 2.
            Add-Line ('rows hold every commit: ' + ([string]$allCommits -eq $countText))
            Add-Line ('files with no line count (binary): ' + $binaryFiles)
            Add-Line ('log lines that were not understood: ' + $unreadLines)
        }
    }
}

# Print the report and copy it to the clipboard, so that the paste holds no console prompt.
foreach ($line in $report) { Write-Host $line }
$report | Set-Clipboard
Write-Host ''
Write-Host ('Copied ' + $report.Count + ' lines to the clipboard.')
