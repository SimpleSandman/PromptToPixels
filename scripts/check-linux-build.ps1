# check-linux-build.ps1
#
# What this proves:
#   That the committed code builds and its everyday tests pass on Linux, using the official .NET SDK
#   container image. It answers "is the code Linux compatible?" on a Windows machine, without waiting
#   for the CI pipeline in phase 4.
#
# What it does, in order:
#   1. Checks that Docker is reachable and is running Linux containers.
#   2. Exports the committed files at HEAD into a new temp folder, with LF line endings, the way a
#      Linux checkout would have them. Uncommitted changes are NOT tested.
#   3. Uses the .NET SDK image if it is already on this computer. Pulls it only when it is missing
#      (a large download). Version 2 change: version 1 always pulled, which failed when Docker's
#      sign-in helper was not on PATH, even though the image was already here.
#   4. Starts one container with the export mounted READ-ONLY. Inside, it copies the files to /work
#      and runs:  dotnet test --filter-not-trait Category=Benchmark
#      The container cannot write to this computer. Docker removes it when it exits (--rm).
#   5. Writes the container's output to artifacts\linux-check\linux-check-output.txt under the
#      repository root, a folder git ignores, and deletes the temp folder it created.
#
# What it does not do:
#   It does not change the repository, does not touch ComfyUI or LM Studio, and does not use the GPU.
#   The SDK image stays on disk afterwards (remove it yourself with "docker rmi" if you want).
#
# How to run (from the repository root, Windows PowerShell 5.1):
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\check-linux-build.ps1
#
# History: versions 1 and 2 were kept outside the repository. Version 2 ran four times between
# 2026-11-16 and 2026-11-18 and gave the expected test counts each time. Version 3 moved the
# script into scripts, takes the repository root from its own location, and writes its log
# under artifacts.

param(
    # Folder that holds PromptToPixels.slnx. Empty means the repository this script lives in. The
    # default is set in the script body, because automatic variables are not reliable inside a
    # param block.
    [string]$RepoPath = '',

    # The Linux SDK image to test with. The tag follows the SDK line pinned in global.json.
    [string]$Image = 'mcr.microsoft.com/dotnet/sdk:10.0'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# ---------------------------------------------------------------------------------------------
# Paths. The script lives in <repo>\scripts, so the repository root is the parent of its folder.
# The log goes under <repo>\artifacts, which .gitignore excludes, so it never shows up in git.
# ---------------------------------------------------------------------------------------------
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path

if ($RepoPath -eq '') {
    $RepoPath = Split-Path -Parent $scriptDir
}

if (-not (Test-Path -LiteralPath (Join-Path $RepoPath 'PromptToPixels.slnx'))) {
    throw 'PromptToPixels.slnx was not found. Keep this script in <repo>\scripts, or pass -RepoPath.'
}

$logDir = Join-Path (Join-Path $RepoPath 'artifacts') 'linux-check'
$logPath = Join-Path $logDir 'linux-check-output.txt'

# ---------------------------------------------------------------------------------------------
# Step 1: Docker must be reachable and must run Linux containers.
# Native commands are never combined with 2>&1 here. In Windows PowerShell 5.1 that turns every
# stderr line into an error record, which would stop the script under ErrorActionPreference Stop.
# ---------------------------------------------------------------------------------------------
Write-Host 'Step 1: checking Docker...'
$serverOs = ''
try {
    $serverOs = [string](& docker version --format '{{.Server.Os}}')
}
catch {
    throw 'The docker command was not found. Install or start Docker Desktop and try again.'
}
if ($LASTEXITCODE -ne 0) {
    throw 'Docker is not reachable. Start Docker Desktop and try again.'
}
if ($serverOs.Trim() -ne 'linux') {
    throw ('Docker is running "' + $serverOs.Trim() + '" containers. Switch Docker Desktop to Linux containers.')
}

# ---------------------------------------------------------------------------------------------
# Step 2: export the committed files at HEAD.
# "git archive" converts line endings like a checkout does, so on Windows it would write CRLF.
# The two -c settings make it write LF instead, which is what a Linux checkout holds.
# ---------------------------------------------------------------------------------------------
Write-Host 'Step 2: exporting the committed files at HEAD...'
$commit = [string](& git -C $RepoPath rev-parse --short HEAD)
if ($LASTEXITCODE -ne 0) { throw 'git rev-parse failed. Is this a git repository?' }
$branch = [string](& git -C $RepoPath rev-parse --abbrev-ref HEAD)
$dirty = @(& git -C $RepoPath status --porcelain)
if ($dirty.Count -gt 0) {
    Write-Host ('  Note: ' + $dirty.Count + ' uncommitted change(s) exist. They are NOT part of this check.')
}

# A new folder with a random name under the temp folder. Everything the script creates is in here.
$work = Join-Path ([System.IO.Path]::GetTempPath()) ('p2p-linux-check-' + [System.Guid]::NewGuid().ToString('N'))
$exportDir = Join-Path $work 'src'
$zipPath = Join-Path $work 'head.zip'

$exitCode = 1
$lines = New-Object 'System.Collections.Generic.List[string]'

try {
    New-Item -ItemType Directory -Path $work | Out-Null

    & git -C $RepoPath -c core.autocrlf=false -c core.eol=lf archive --format=zip -o $zipPath HEAD
    if ($LASTEXITCODE -ne 0) { throw 'git archive failed.' }

    # Unzip with .NET directly. It creates the destination folder.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::ExtractToDirectory($zipPath, $exportDir)

    # -----------------------------------------------------------------------------------------
    # Step 3: use the image if it is already on this computer, and pull it only when it is missing.
    # "docker images --quiet <name>" prints the image id when the image exists and nothing when it
    # does not. It talks to the local Docker engine only, so it needs no registry sign-in.
    # A pull is its own step so the download progress is visible.
    # -----------------------------------------------------------------------------------------
    Write-Host ('Step 3: looking for ' + $Image + ' on this computer...')
    $localId = [string](& docker images --quiet $Image)
    if ($LASTEXITCODE -ne 0) { throw 'docker images failed.' }

    if ($localId.Trim() -eq '') {
        Write-Host '  Not found locally. Pulling it (a large download)...'
        & docker pull $Image
        if ($LASTEXITCODE -ne 0) {
            throw ('docker pull failed. If the message above names docker-credential-desktop, the folder that ' +
                'holds that program is not on PATH in this terminal.')
        }
    }
    else {
        Write-Host ('  Found locally (image id ' + $localId.Trim() + '). No download needed.')
    }

    # The image digest pins exactly which image was tested. Not fatal if it cannot be read.
    $digest = [string](& docker image inspect --format '{{index .RepoDigests 0}}' $Image)
    if ($LASTEXITCODE -ne 0) { $digest = '(not available)' }

    # -----------------------------------------------------------------------------------------
    # Step 4: run the tests in one container.
    #   --rm              Docker removes the container when it exits.
    #   --mount ...,readonly   the export is visible at /src and cannot be written to.
    #   The two -e settings turn off .NET CLI telemetry and the logo banner.
    # The inner command has no quotes on purpose: Windows PowerShell 5.1 mangles embedded double
    # quotes when it passes arguments to a program. "Category=Benchmark" needs none in sh.
    # The parentheses plus "2>&1" send every command's errors to the same stream as its output,
    # inside the container, so PowerShell only ever reads one stream.
    # -----------------------------------------------------------------------------------------
    Write-Host 'Step 4: building and testing inside a Linux container...'
    $inner = '(cp -r /src /work && cd /work && uname -srm && dotnet --version && dotnet test --filter-not-trait Category=Benchmark) 2>&1'
    $mount = 'type=bind,source=' + $exportDir + ',target=/src,readonly'

    $lines.Add('Linux check for PromptToPixels')
    $lines.Add('Commit: ' + $commit + ' on ' + $branch)
    $lines.Add('Image: ' + $Image)
    $lines.Add('Image digest: ' + $digest)
    $lines.Add('Command in the container: ' + $inner)
    $lines.Add('----- container output -----')

    # Show each line as it arrives and keep a copy for the log.
    & docker run --rm --mount $mount -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 $Image sh -c $inner | ForEach-Object {
        $text = [string]$_
        Write-Host $text
        $lines.Add($text)
    }
    $exitCode = $LASTEXITCODE

    $lines.Add('----- end of container output -----')
    $lines.Add('Container exit code: ' + $exitCode)
}
finally {
    # Step 5a: delete the temp folder this script created. The name check is a safety net, so this
    # line can never delete anything else.
    if ((Test-Path -LiteralPath $work) -and ($work -like '*p2p-linux-check-*')) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}

# ---------------------------------------------------------------------------------------------
# Step 5b: write the log as UTF-8 without a BOM. The container output holds container paths only.
# The replace below is a second guard, in case a line ever carries this computer's profile path.
# ---------------------------------------------------------------------------------------------
$clean = New-Object 'System.Collections.Generic.List[string]'
foreach ($line in $lines) {
    $clean.Add($line.Replace($env:USERPROFILE, 'C:\Users\example'))
}
# -Force makes New-Item succeed when the folder already exists.
New-Item -ItemType Directory -Path $logDir -Force | Out-Null
[System.IO.File]::WriteAllLines($logPath, $clean, (New-Object System.Text.UTF8Encoding($false)))

Write-Host ''
if ($exitCode -eq 0) {
    Write-Host 'LINUX CHECK PASSED: the build and the everyday tests succeeded in the Linux container.'
}
else {
    Write-Host ('LINUX CHECK FAILED: the container exited with code ' + $exitCode + '.')
}
Write-Host 'The output was saved as artifacts\linux-check\linux-check-output.txt under the repository root.'
exit $exitCode
