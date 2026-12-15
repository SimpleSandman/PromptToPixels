# check-linux-build.ps1
#
# What this proves:
#   That the committed code builds and its everyday tests pass on Linux, using the official .NET SDK
#   container image. Since version 4 this includes the tests that need a database: the script starts
#   a throwaway PostgreSQL for them. It answers "is the code Linux compatible?" on a Windows machine,
#   without waiting for the CI pipeline in phase 4.
#
# What it does, in order:
#   1. Checks that Docker is reachable and is running Linux containers.
#   2. Exports the committed files at HEAD into a new temp folder, with LF line endings, the way a
#      Linux checkout would have them. Uncommitted changes are NOT tested.
#   3. Uses the .NET SDK image and the Postgres image if they are already on this computer, and
#      pulls one only when it is missing. The Postgres image name is read from the compose.yaml
#      that was exported in step 2, so this check and Docker Compose always use the same version.
#   4. Creates a private Docker network and starts a throwaway Postgres container on it, with a
#      random password that exists only while the script runs. No port is published, so nothing on
#      this computer can reach that server except containers on the same network. Then it waits
#      until the server accepts connections.
#   5. Starts one SDK container on the same network, with the export mounted READ-ONLY. Inside, it
#      copies the files to /work and runs:  dotnet test --filter-not-trait Category=Benchmark
#      The tests get their connection string from the environment variable
#      ConnectionStrings__PromptToPixels, which overrides the user secret used on Windows.
#      The container cannot write to this computer. Docker removes it when it exits (--rm).
#   6. Removes the Postgres container with its data, removes the network, restores the two
#      environment variables it set, deletes the temp folder, and writes the SDK container's
#      output to artifacts\linux-check\linux-check-output.txt under the repository root, a folder
#      git ignores. The cleanup also runs when a step fails.
#
# What it does not do:
#   It does not change the repository, does not touch ComfyUI or LM Studio, and does not use the GPU.
#   It does not touch the Postgres that "docker compose up" starts, its volume, or the .env file:
#   the throwaway server has its own name, its own network, and its own password.
#   Both images stay on disk afterwards (remove them yourself with "docker rmi" if you want).
#
# Names this script owns:
#   The container p2p-linux-check-postgres and the network p2p-linux-check. A run removes leftovers
#   with exactly these names before it starts, so a run that was killed cleans up on the next run.
#   Do not give these names to anything else.
#
# How to run (from the repository root, Windows PowerShell 5.1):
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\check-linux-build.ps1
#
# History: versions 1 and 2 were kept outside the repository. Version 2 ran four times between
# 2026-11-16 and 2026-11-18 and gave the expected test counts each time. Version 3 moved the
# script into scripts, takes the repository root from its own location, and writes its log
# under artifacts. Version 4 (2026-12-01) adds the throwaway Postgres and the private network,
# because the tests of PromptToPixels.Data.Tests fail, by design, when no database answers.
# Version 5 (2026-12-10) runs one test project at a time, because two test projects create
# scratch databases on the same server and one test compares the server's scratch databases.
# Version 6 (2026-12-15) lets the test projects run side by side again, because that test now
# asks the server for one database by name.

param(
    # Folder that holds PromptToPixels.slnx. Empty means the repository this script lives in. The
    # default is set in the script body, because automatic variables are not reliable inside a
    # param block.
    [string]$RepoPath = '',

    # The Linux SDK image to test with. The tag follows the SDK line pinned in global.json.
    [string]$Image = 'mcr.microsoft.com/dotnet/sdk:10.0',

    # The Postgres image for the throwaway server. Empty means: read it from the "image:" line of
    # the compose.yaml exported at HEAD, so the version is written down in one place only.
    [string]$PostgresImage = '',

    # How many rounds to wait for the throwaway Postgres to accept connections. A round is one
    # check plus a pause of one second.
    [int]$ReadySeconds = 60
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# ---------------------------------------------------------------------------------------------
# Helper functions. Each one asks Docker for a list first and compares names exactly, instead of
# running a remove command that may fail. A failing Docker command writes to stderr, and this
# script never redirects stderr (see step 1), so asking first keeps the output free of error
# lines that mean nothing. The "name" filter of Docker matches part of a name, which is why the
# exact comparison is done here.
# ---------------------------------------------------------------------------------------------

# Returns $true when a container with exactly this name exists. Without -All only running
# containers count. With -All stopped ones count too.
function Test-CheckContainer {
    param([string]$Name, [switch]$All)

    if ($All) {
        $found = @(& docker ps --all --filter ('name=' + $Name) --format '{{.Names}}')
    }
    else {
        $found = @(& docker ps --filter ('name=' + $Name) --format '{{.Names}}')
    }
    foreach ($item in $found) {
        if (([string]$item).Trim() -eq $Name) { return $true }
    }
    return $false
}

# Removes the container with exactly this name, running or not, together with its anonymous
# volumes, which is where the Postgres image keeps its data. Does nothing when no such container
# exists.
function Remove-CheckContainer {
    param([string]$Name)

    if (Test-CheckContainer -Name $Name -All) {
        & docker rm --force --volumes $Name | Out-Null
    }
}

# Returns $true when a network with exactly this name exists.
function Test-CheckNetwork {
    param([string]$Name)

    $found = @(& docker network ls --filter ('name=' + $Name) --format '{{.Name}}')
    foreach ($item in $found) {
        if (([string]$item).Trim() -eq $Name) { return $true }
    }
    return $false
}

# Removes the network with exactly this name. Does nothing when no such network exists. Docker
# refuses to remove a network that still has a container on it, so the container goes first.
function Remove-CheckNetwork {
    param([string]$Name)

    if (Test-CheckNetwork -Name $Name) {
        & docker network rm $Name | Out-Null
    }
}

# Makes sure an image is on this computer, and pulls it only when it is missing.
# "docker images --quiet <name>" prints the image id when the image exists and nothing when it
# does not. It talks to the local Docker engine only, so it needs no registry sign-in.
# A pull is its own step so the download progress is visible.
function Confirm-LocalImage {
    param([string]$Name)

    Write-Host ('  Looking for ' + $Name + ' on this computer...')
    $localId = [string](& docker images --quiet $Name)
    if ($LASTEXITCODE -ne 0) { throw 'docker images failed.' }

    if ($localId.Trim() -eq '') {
        Write-Host '  Not found locally. Pulling it (a large download)...'
        & docker pull $Name | Out-Host
        if ($LASTEXITCODE -ne 0) {
            throw ('docker pull failed. If the message above names docker-credential-desktop, the folder that ' +
                'holds that program is not on PATH in this terminal.')
        }
    }
    else {
        Write-Host ('  Found locally (image id ' + $localId.Trim() + '). No download needed.')
    }
}

# Returns the digest that pins exactly which image was used. Not fatal if it cannot be read.
function Get-ImageDigest {
    param([string]$Name)

    $digest = [string](& docker image inspect --format '{{index .RepoDigests 0}}' $Name)
    if ($LASTEXITCODE -ne 0) { return '(not available)' }
    return $digest.Trim()
}

# Puts one environment variable of this process back as it was before the script changed it.
# $null means the variable did not exist before, so it is removed again.
function Restore-ProcessVariable {
    param([string]$Name, $Previous)

    if ($null -eq $Previous) {
        if (Test-Path -LiteralPath ('Env:\' + $Name)) {
            Remove-Item -LiteralPath ('Env:\' + $Name)
        }
    }
    else {
        [System.Environment]::SetEnvironmentVariable($Name, [string]$Previous)
    }
}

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
# Names and settings of the throwaway Postgres. The user and the database carry the same name,
# because the image creates a database named after the user. The values are this script's own:
# they do not have to match the Postgres that Docker Compose runs.
# ---------------------------------------------------------------------------------------------
$networkName = 'p2p-linux-check'
$postgresName = 'p2p-linux-check-postgres'
$postgresUser = 'prompttopixels'

# The two environment variables this script sets in its own process, so that Docker can copy them
# into the containers. "docker run -e NAME" with no value takes the value from the environment of
# the docker command. That keeps the password off every command line and out of the log.
# Their values from before are remembered here and put back in step 6, also when a step fails.
# This matters when the script runs inside an open terminal: a leftover POSTGRES_PASSWORD would
# override the .env file the next time "docker compose up" runs in that terminal.
$passwordVariable = 'POSTGRES_PASSWORD'
$connectionVariable = 'ConnectionStrings__PromptToPixels'
$previousPassword = [System.Environment]::GetEnvironmentVariable($passwordVariable)
$previousConnection = [System.Environment]::GetEnvironmentVariable($connectionVariable)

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

# A new folder with a random name under the temp folder. Every file the script creates is in here.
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
    # Step 3: the two images.
    # The Postgres image name comes from the exported compose.yaml unless -PostgresImage was given.
    # The file is read as plain lines: a line that, without its indentation, starts with "image:"
    # and names a postgres image. Comment lines start with "#", so they never match. Exactly one
    # such line must exist, otherwise the script stops instead of guessing.
    # -----------------------------------------------------------------------------------------
    Write-Host 'Step 3: checking the images...'
    if ($PostgresImage -eq '') {
        $composePath = Join-Path $exportDir 'compose.yaml'
        if (-not (Test-Path -LiteralPath $composePath)) {
            throw 'compose.yaml was not found at HEAD. Commit it first, or pass -PostgresImage.'
        }
        $imageNames = New-Object 'System.Collections.Generic.List[string]'
        foreach ($composeLine in [System.IO.File]::ReadAllLines($composePath)) {
            $trimmed = $composeLine.Trim()
            if ($trimmed.StartsWith('image:')) {
                $imageName = $trimmed.Substring('image:'.Length).Trim()
                if ($imageName.StartsWith('postgres:')) { $imageNames.Add($imageName) }
            }
        }
        if ($imageNames.Count -ne 1) {
            throw ('Expected exactly one postgres image line in compose.yaml and found ' + $imageNames.Count +
                '. Pass -PostgresImage to name the image.')
        }
        $PostgresImage = $imageNames[0]
    }

    Confirm-LocalImage -Name $Image
    Confirm-LocalImage -Name $PostgresImage
    $digest = Get-ImageDigest -Name $Image
    $postgresDigest = Get-ImageDigest -Name $PostgresImage

    # -----------------------------------------------------------------------------------------
    # Step 4: a throwaway Postgres on a private network.
    #
    # Leftovers first: a run that was killed may have left the container or the network behind.
    #
    # The network is a user-defined bridge network (the default kind that "docker network create"
    # makes). On such a network a container can reach another one by its container name, so the
    # tests use the container name as the host. No -p option is given, so no port is published.
    #
    # The password is 16 random bytes written as 32 hex digits. It is used only by this run and
    # is gone when the container is removed.
    # -----------------------------------------------------------------------------------------
    Write-Host 'Step 4: starting a throwaway Postgres on a private network...'
    Remove-CheckContainer -Name $postgresName
    Remove-CheckNetwork -Name $networkName

    & docker network create $networkName | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'docker network create failed.' }

    $randomBytes = New-Object 'System.Byte[]' 16
    $generator = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $generator.GetBytes($randomBytes)
    }
    finally {
        $generator.Dispose()
    }
    $password = [System.BitConverter]::ToString($randomBytes).Replace('-', '').ToLowerInvariant()

    # Both values go into this process's environment, and Docker copies them from there (see the
    # comment where the two variable names are set). The connection string names the container as
    # the host and 5432 as the port, the port Postgres listens on inside its container.
    [System.Environment]::SetEnvironmentVariable($passwordVariable, $password)
    [System.Environment]::SetEnvironmentVariable($connectionVariable,
        ('Host=' + $postgresName + ';Port=5432;Database=' + $postgresUser + ';Username=' + $postgresUser +
        ';Password=' + $password))

    #   --detach          run in the background. The command prints the container id, which is not needed.
    #   --name            the name the tests use as the host, and the name the cleanup removes.
    #   --network         attach it to the private network. There is no -p, so no port is published.
    #   -e POSTGRES_USER=...   the image creates this superuser and a database of the same name.
    #   -e POSTGRES_PASSWORD   no value here: Docker takes it from this process's environment.
    # There is no --rm on purpose. If the server fails to start, its log is still there to print,
    # and step 6 removes the container either way.
    & docker run --detach --name $postgresName --network $networkName -e ('POSTGRES_USER=' + $postgresUser) -e $passwordVariable $PostgresImage | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'docker run for the throwaway Postgres failed.' }

    # Wait until the server accepts connections. pg_isready runs inside the Postgres container and
    # asks over TCP (-h 127.0.0.1) on purpose: while the image sets itself up on first start, a
    # temporary server answers on the Unix socket only, so a check over the socket could pass too
    # early. pg_isready exits with 0 when the server accepts connections.
    # Each round first checks that the container is still running, because a container that has
    # stopped will never become ready, and "docker exec" on it would only print errors.
    Write-Host ('  Waiting for it to accept connections (up to ' + $ReadySeconds + ' rounds, about a second each)...')
    $ready = $false
    for ($attempt = 1; $attempt -le $ReadySeconds; $attempt++) {
        if (-not (Test-CheckContainer -Name $postgresName)) { break }
        & docker exec $postgresName pg_isready -h 127.0.0.1 -U $postgresUser -d $postgresUser | Out-Null
        if ($LASTEXITCODE -eq 0) {
            $ready = $true
            break
        }
        Start-Sleep -Seconds 1
    }
    if (-not $ready) {
        # The server's own log says why. It goes to the screen only, not into the log file.
        Write-Host '  The throwaway Postgres did not become ready. The last lines of its log:'
        if (Test-CheckContainer -Name $postgresName -All) {
            & docker logs --tail 40 $postgresName | Out-Host
        }
        throw 'The throwaway Postgres did not accept connections in time.'
    }
    Write-Host ('  Ready after ' + $attempt + ' round(s).')

    # -----------------------------------------------------------------------------------------
    # Step 5: run the tests in one container.
    #   --rm              Docker removes the container when it exits.
    #   --network         the same private network, so the host name of the Postgres container resolves.
    #   --mount ...,readonly   the export is visible at /src and cannot be written to.
    #   The first two -e settings turn off .NET CLI telemetry and the logo banner.
    #   -e ConnectionStrings__PromptToPixels   no value here: Docker takes it from this process's
    #                     environment. In .NET configuration the double underscore stands for a colon,
    #                     so the tests read it as ConnectionStrings:PromptToPixels.
    # The inner command has no quotes on purpose: Windows PowerShell 5.1 mangles embedded double
    # quotes when it passes arguments to a program. "Category=Benchmark" needs none in sh.
    # The parentheses plus "2>&1" send every command's errors to the same stream as its output,
    # inside the container, so PowerShell only ever reads one stream.
    # -----------------------------------------------------------------------------------------
    Write-Host 'Step 5: building and testing inside a Linux container...'
    $inner = '(cp -r /src /work && cd /work && uname -srm && dotnet --version && dotnet test --filter-not-trait Category=Benchmark) 2>&1'
    $mount = 'type=bind,source=' + $exportDir + ',target=/src,readonly'

    $lines.Add('Linux check for PromptToPixels')
    $lines.Add('Commit: ' + $commit + ' on ' + $branch)
    $lines.Add('Image: ' + $Image)
    $lines.Add('Image digest: ' + $digest)
    $lines.Add('Postgres image: ' + $PostgresImage)
    $lines.Add('Postgres image digest: ' + $postgresDigest)
    $lines.Add('Postgres: a throwaway container on a private network, no published port, random password')
    $lines.Add('Command in the container: ' + $inner)
    $lines.Add('----- container output -----')

    # Show each line as it arrives and keep a copy for the log. The tests are written so that they
    # never print a connection string or a password. The replace is a second guard: if a line ever
    # carried this run's password, it would be shown and saved as <password> instead.
    & docker run --rm --network $networkName --mount $mount -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 -e $connectionVariable $Image sh -c $inner | ForEach-Object {
        $text = ([string]$_).Replace($password, '<password>')
        Write-Host $text
        $lines.Add($text)
    }
    $exitCode = $LASTEXITCODE

    $lines.Add('----- end of container output -----')
    $lines.Add('Container exit code: ' + $exitCode)
}
finally {
    # Step 6a: put the two environment variables back as they were. Normally neither one was set
    # before, so both are removed again.
    Restore-ProcessVariable -Name $passwordVariable -Previous $previousPassword
    Restore-ProcessVariable -Name $connectionVariable -Previous $previousConnection

    # Step 6b: remove the Postgres container with its data, then the network. Both functions do
    # nothing when there is nothing to remove, so this is safe after a failure in any step.
    Write-Host 'Step 6: removing the throwaway Postgres and the network...'
    Remove-CheckContainer -Name $postgresName
    Remove-CheckNetwork -Name $networkName

    # Step 6c: delete the temp folder this script created. The name check is a safety net, so this
    # line can never delete anything else.
    if ((Test-Path -LiteralPath $work) -and ($work -like '*p2p-linux-check-*')) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}

# ---------------------------------------------------------------------------------------------
# Step 6d: write the log as UTF-8 without a BOM. The container output holds container paths only.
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
