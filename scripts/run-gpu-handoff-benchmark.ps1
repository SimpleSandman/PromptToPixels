#Requires -Version 5.1
<#
.SYNOPSIS
Runs the GPU handoff benchmark: the one test tagged Category=Benchmark in PromptToPixels.Harness.Tests.

.DESCRIPTION
The benchmark test drives a real round trip on the GPU: it generates two images through ComfyUI, frees
ComfyUI's memory, loads the local LLM, and ejects it again. It writes one CSV file and one JSON file per
run under artifacts\harness and fails when a threshold is exceeded.

Because that run loads and unloads models on the real GPU, the test skips itself unless the environment
variable PROMPTTOPIXELS_RUN_BENCHMARK is exactly 1. This script is the one place that sets it. It sets the
variable for this PowerShell process only and puts the old value back when it finishes, so the variable
never stays behind for Visual Studio or a later "dotnet test" to pick up.

What the script does, in order:
  1. Reads the video driver versions from Windows and the selected LLM runtime from "lms runtime ls",
     and hands them to the test through environment variables. The test writes them into the JSON file.
  2. Sets the opt-in variable and runs the benchmark test with "dotnet test".
  3. Restores every variable it touched, even when the run fails or is stopped with Ctrl+C.
  4. Prints the files the run wrote, and exits with the exit code of "dotnet test".

Before a real run: ComfyUI must be running at its usual address, LM Studio must be installed with "lms"
on PATH, and other GPU-heavy programs should be closed so the readings are comparable.

.PARAMETER CheckInterlock
Runs the test with the opt-in variable cleared. This proves the interlock: the test must be reported as
skipped, nothing may be loaded on the GPU, and no file may be written. The script fails if a file appears.

.PARAMETER ForceFailure
Asks the test to use a warm-generation limit of zero, so a real run has to fail. This proves, end to end,
that an exceeded threshold fails the command. The run is a real GPU run.

.PARAMETER MetadataOnly
Reads and prints the driver and runtime strings, then stops. It starts no test and sets no variable.
Use it to check what would be recorded before a real run.

.EXAMPLE
.\scripts\run-gpu-handoff-benchmark.ps1
A real run. Expect 1 test, passed, and two new files under artifacts\harness.

.EXAMPLE
.\scripts\run-gpu-handoff-benchmark.ps1 -CheckInterlock
Expect 1 test, skipped, and no new file.

.EXAMPLE
.\scripts\run-gpu-handoff-benchmark.ps1 -ForceFailure
Expect 1 test, failed, two new files, and a nonzero exit code.

.NOTES
Written for Windows PowerShell 5.1. ASCII only, because Windows PowerShell 5.1 reads a script without a
byte order mark in the system code page.
Run it from a PowerShell prompt, by hand. It is not part of the everyday test command.
#>
[CmdletBinding()]
param(
    [switch]$CheckInterlock,
    [switch]$ForceFailure,
    [switch]$MetadataOnly
)

# Strict mode turns a mistyped variable or property name into an error instead of a silent empty value.
Set-StrictMode -Version 2.0
# Stop on the first PowerShell error, so a failed step cannot be followed by a run that looks normal.
$ErrorActionPreference = 'Stop'

# ---------------------------------------------------------------------------------------------------
# Names shared with the test project. The test reads exactly these variables, so the two must agree.
# ---------------------------------------------------------------------------------------------------

# The opt-in. The test runs only when this is exactly 1.
$OptInVariable = 'PROMPTTOPIXELS_RUN_BENCHMARK'
# The forced failure. The test uses a warm-generation limit of zero only when this is exactly 1.
$ForceFailureVariable = 'PROMPTTOPIXELS_FORCE_FAILURE'
# Free text for the JSON file: every video controller with its driver version.
$DriverVariable = 'PROMPTTOPIXELS_GPU_DRIVER'
# Free text for the JSON file: the selected LLM runtime and its version.
$RuntimeVariable = 'PROMPTTOPIXELS_LLM_RUNTIME'
$RuntimeVersionVariable = 'PROMPTTOPIXELS_LLM_RUNTIME_VERSION'

# The text the JSON file holds for a value that was not collected. It matches RunMetadata.NotRecorded.
$NotRecorded = 'not recorded'

# The test project, relative to the repository root, and the folder the run writes to.
$TestProject = 'tests\PromptToPixels.Harness.Tests\PromptToPixels.Harness.Tests.csproj'
$OutputFolder = 'artifacts\harness'

# How long "lms runtime ls" may take before it is stopped. It only lists installed engines.
$LmsTimeoutSeconds = 30

# ---------------------------------------------------------------------------------------------------
# Functions. None of them writes output, so a return value is never mixed with a message.
# ---------------------------------------------------------------------------------------------------

# Reads one environment variable of this process. Returns $null when it is not set.
function Get-ProcessVariable {
    param([string]$Name)
    return [Environment]::GetEnvironmentVariable($Name, [EnvironmentVariableTarget]::Process)
}

# Sets one environment variable for this process and the programs it starts. An empty or missing value
# removes the variable, which is how Windows PowerShell 5.1 on .NET Framework treats an empty value.
# Process scope on purpose: a user-level or machine-level value would outlive this script.
function Set-ProcessVariable {
    param([string]$Name, [string]$Value)
    [Environment]::SetEnvironmentVariable($Name, $Value, [EnvironmentVariableTarget]::Process)
}

# Builds the driver text: every video controller Windows lists, sorted by name, as
# "<name> <driver version>" joined by "; ". All controllers are recorded, not only the one in use,
# because nothing in this script can tell which controller the GPU counters belong to.
# Returns a table with Value (the text, or "not recorded") and Note (why, when it was not recorded).
function Get-DriverText {
    try {
        $controllers = @(Get-CimInstance -ClassName Win32_VideoController -ErrorAction Stop | Sort-Object -Property Name)
    }
    catch {
        return @{ Value = $NotRecorded; Note = ('Win32_VideoController could not be read: ' + $_.Exception.Message) }
    }

    $parts = @()
    foreach ($controller in $controllers) {
        # Adding to an empty string turns a missing value into an empty string instead of an error.
        $controllerName = ('' + $controller.Name).Trim()
        $version = ('' + $controller.DriverVersion).Trim()
        if ($controllerName.Length -eq 0) { continue }
        if ($version.Length -eq 0) { $version = 'unknown version' }
        $parts += ($controllerName + ' ' + $version)
    }

    if ($parts.Count -eq 0) {
        return @{ Value = $NotRecorded; Note = 'Windows listed no video controller with a name.' }
    }
    return @{ Value = ($parts -join '; '); Note = '' }
}

# Finds the selected GGUF runtime in the text that "lms runtime ls" printed.
#
# Observed once, on 2026-11-17: the command printed a table with the columns LLM ENGINE, SELECTED, and
# MODEL FORMAT. A row that was not selected had two words (the engine name and the format). The selected
# row had a mark between them, and the mark showed as different characters depending on the console.
#
# So this never looks at the mark itself. A row counts as selected when it has exactly three words, the
# first holds "@" (name@version), and the last is GGUF. Exactly one such row is required. With none or
# with several the answer is $null, because a guess would put a wrong runtime into the results.
# Returns a table with Runtime and Version, or $null.
function Get-SelectedGgufRuntime {
    param([string]$Text)

    $selected = @()
    foreach ($line in ($Text -split '\r?\n')) {
        $words = @($line.Trim() -split '\s+' | Where-Object { $_.Length -gt 0 })
        if ($words.Count -ne 3) { continue }
        # IndexOf below 1 means there is no "@" or nothing in front of it.
        if ($words[0].IndexOf('@') -lt 1) { continue }
        if ($words[2] -cne 'GGUF') { continue }
        $selected += $words[0]
    }

    if ($selected.Count -ne 1) { return $null }

    # The version is the text after the last "@", so an "@" inside the engine name does no harm.
    $engine = $selected[0]
    $at = $engine.LastIndexOf('@')
    $engineName = $engine.Substring(0, $at)
    $engineVersion = $engine.Substring($at + 1)
    if ($engineVersion.Length -eq 0) { return $null }
    return @{ Runtime = $engineName; Version = $engineVersion }
}

# Runs "lms runtime ls" and returns a table with Runtime, Version, and Note.
# The command is started without a shell and both output streams are captured, because it is not
# known which stream carries the table. It is stopped after a timeout. Observed once, on 2026-11-16:
# a different "lms" command opened a picker and never ended, even with its input closed. So the
# timeout is the guard here, and the closed input is only a second precaution.
# Every failure ends as "not recorded" with a note. A missing version string must not block a run.
function Get-RuntimeText {
    $failed = @{ Runtime = $NotRecorded; Version = $NotRecorded; Note = '' }

    $command = @(Get-Command -Name 'lms.exe' -CommandType Application -ErrorAction SilentlyContinue)
    if ($command.Count -eq 0) {
        $failed.Note = 'lms.exe was not found on PATH.'
        return $failed
    }

    $process = New-Object System.Diagnostics.Process
    try {
        $info = New-Object System.Diagnostics.ProcessStartInfo
        $info.FileName = $command[0].Path
        $info.Arguments = 'runtime ls'
        $info.UseShellExecute = $false
        $info.CreateNoWindow = $true
        $info.RedirectStandardInput = $true
        $info.RedirectStandardOutput = $true
        $info.RedirectStandardError = $true
        # Read both streams as UTF-8, so the mark in the table does not turn into several characters.
        $info.StandardOutputEncoding = [System.Text.Encoding]::UTF8
        $info.StandardErrorEncoding = [System.Text.Encoding]::UTF8
        $process.StartInfo = $info

        [void]$process.Start()
        # Closed input: a command that reads a line gets an end of input instead of waiting for a key.
        $process.StandardInput.Close()
        # Both streams are read at the same time. Reading one to the end first can block forever
        # when the other one fills its buffer.
        $outputTask = $process.StandardOutput.ReadToEndAsync()
        $errorTask = $process.StandardError.ReadToEndAsync()

        if (-not $process.WaitForExit($LmsTimeoutSeconds * 1000)) {
            try { $process.Kill() } catch { }
            $failed.Note = ('lms runtime ls did not finish within ' + $LmsTimeoutSeconds + ' seconds and was stopped.')
            return $failed
        }

        # The process has ended. Give the two readers a moment to drain what is left in the pipes.
        # A bounded wait, in case a program that lms started still holds a pipe open.
        $tasks = [System.Threading.Tasks.Task[]]@($outputTask, $errorTask)
        if (-not [System.Threading.Tasks.Task]::WaitAll($tasks, 5000)) {
            $failed.Note = 'The output of lms runtime ls could not be read to the end.'
            return $failed
        }

        if ($process.ExitCode -ne 0) {
            $failed.Note = ('lms runtime ls ended with exit code ' + $process.ExitCode + '.')
            return $failed
        }

        $found = Get-SelectedGgufRuntime -Text ($outputTask.Result + [Environment]::NewLine + $errorTask.Result)
        if ($null -eq $found) {
            $failed.Note = 'The output of lms runtime ls did not have exactly one selected GGUF row.'
            return $failed
        }
        return @{ Runtime = $found.Runtime; Version = $found.Version; Note = '' }
    }
    catch {
        $failed.Note = ('lms runtime ls could not be run: ' + $_.Exception.Message)
        return $failed
    }
    finally {
        $process.Dispose()
    }
}

# Lists the names of the files in a folder as a lookup table. A missing folder gives an empty table.
function Get-FileNameSet {
    param([string]$Folder)
    $names = @{}
    if (Test-Path -LiteralPath $Folder -PathType Container) {
        foreach ($file in @(Get-ChildItem -LiteralPath $Folder -File)) { $names[$file.Name] = $true }
    }
    return $names
}

# ---------------------------------------------------------------------------------------------------
# Main part
# ---------------------------------------------------------------------------------------------------

# The switches describe three different jobs, so combining them is refused instead of guessed at.
if ($MetadataOnly -and ($CheckInterlock -or $ForceFailure)) {
    throw '-MetadataOnly cannot be combined with -CheckInterlock or -ForceFailure.'
}
if ($CheckInterlock -and $ForceFailure) {
    throw '-CheckInterlock and -ForceFailure cannot be combined: one must skip the run and the other needs a real run.'
}

# The repository root is the parent of the folder this script is in. It is worked out here in the script
# body, not in the param block, where the script's own path is not yet known in Windows PowerShell 5.1.
$scriptFolder = Split-Path -Parent $MyInvocation.MyCommand.Path
$repositoryRoot = Split-Path -Parent $scriptFolder
if (-not (Test-Path -LiteralPath (Join-Path $repositoryRoot 'PromptToPixels.slnx') -PathType Leaf)) {
    throw 'PromptToPixels.slnx was not found one folder above this script. Run the script from its place in the repository.'
}
$outputPath = Join-Path $repositoryRoot $OutputFolder

# Step 1: the two strings for the JSON file. An interlock check records nothing, so it skips this.
$driver = @{ Value = $NotRecorded; Note = 'Not collected for an interlock check.' }
$runtime = @{ Runtime = $NotRecorded; Version = $NotRecorded; Note = 'Not collected for an interlock check.' }
if (-not $CheckInterlock) {
    $driver = Get-DriverText
    $runtime = Get-RuntimeText
}

Write-Output ('Video driver:        ' + $driver.Value)
if ($driver.Note.Length -gt 0) { Write-Output ('  note: ' + $driver.Note) }
Write-Output ('LLM runtime:         ' + $runtime.Runtime)
Write-Output ('LLM runtime version: ' + $runtime.Version)
if ($runtime.Note.Length -gt 0) { Write-Output ('  note: ' + $runtime.Note) }

if ($MetadataOnly) {
    Write-Output 'Metadata only: no test was started and no variable was set.'
    exit 0
}

# Say what a correct run looks like before it starts, so the result can be judged against it.
Write-Output ''
if ($CheckInterlock) {
    Write-Output 'Interlock check: the opt-in variable is cleared for this run.'
    Write-Output 'Expected: 1 test, skipped. Nothing is loaded on the GPU and no file is written.'
}
elseif ($ForceFailure) {
    Write-Output 'Forced failure: a real GPU run with a warm-generation limit of zero.'
    Write-Output 'Expected: 1 test, failed. Two new files, and a nonzero exit code.'
}
else {
    Write-Output 'Real GPU run.'
    Write-Output 'Expected: 1 test, passed. Two new files.'
}
Write-Output ''

# Remember every variable this script may change, so the finally block can put each one back.
$touched = @($OptInVariable, $ForceFailureVariable, $DriverVariable, $RuntimeVariable, $RuntimeVersionVariable)
$saved = @{}
foreach ($variable in $touched) { $saved[$variable] = Get-ProcessVariable -Name $variable }

# The files that exist before the run. Anything else found afterwards was written by this run.
$filesBefore = Get-FileNameSet -Folder $outputPath

# Checked before anything is set: without dotnet there is nothing to run.
if (@(Get-Command -Name 'dotnet.exe' -CommandType Application -ErrorAction SilentlyContinue).Count -eq 0) {
    throw 'dotnet.exe was not found on PATH.'
}

# Starts as a failure, so a run that never reaches "dotnet test" cannot end with exit code 0.
$exitCode = 1
Push-Location -LiteralPath $repositoryRoot
try {
    # Step 2: set the variables. Every one is set or cleared on every run, so a value left in this
    # console by something else cannot leak into the run.
    if ($CheckInterlock) { Set-ProcessVariable -Name $OptInVariable -Value '' }
    else { Set-ProcessVariable -Name $OptInVariable -Value '1' }

    if ($ForceFailure) { Set-ProcessVariable -Name $ForceFailureVariable -Value '1' }
    else { Set-ProcessVariable -Name $ForceFailureVariable -Value '' }

    Set-ProcessVariable -Name $DriverVariable -Value $driver.Value
    Set-ProcessVariable -Name $RuntimeVariable -Value $runtime.Runtime
    Set-ProcessVariable -Name $RuntimeVersionVariable -Value $runtime.Version

    # The benchmark test, and only that test. The output is not redirected, so it shows as it happens.
    # Run from the repository root, where global.json pins the SDK and the test runner.
    # "Continue" for this one call: when a caller redirects this script's output, Windows PowerShell 5.1
    # turns every line a program writes to its error stream into an error record, and "Stop" would then
    # end the script on the first such line. The exit code, not the error stream, decides the result.
    $ErrorActionPreference = 'Continue'
    # Cleared first, so an exit code left in this console by an earlier program cannot be read as this run's.
    $global:LASTEXITCODE = 1
    & dotnet test --project $TestProject --filter-trait 'Category=Benchmark'
    $exitCode = $LASTEXITCODE
}
finally {
    $ErrorActionPreference = 'Stop'
    # Step 3: put every variable back, also after an error or Ctrl+C.
    foreach ($variable in $touched) { Set-ProcessVariable -Name $variable -Value $saved[$variable] }
    Pop-Location
}

# Step 4: print what the run wrote. Paths are shown relative to the repository root, so the printed
# text holds no user name and can be pasted as it is.
$filesAfter = Get-FileNameSet -Folder $outputPath
$newFiles = @($filesAfter.Keys | Where-Object { -not $filesBefore.ContainsKey($_) } | Sort-Object)

Write-Output ''
Write-Output ('New files in ' + $OutputFolder + ': ' + $newFiles.Count)
foreach ($fileName in $newFiles) {
    Write-Output ''
    Write-Output ('----- ' + $OutputFolder + '\' + $fileName + ' -----')
    Get-Content -LiteralPath (Join-Path $outputPath $fileName) -Encoding UTF8
}

Write-Output ''
Write-Output ('dotnet test exit code: ' + $exitCode)

# An interlock check that wrote a file did not skip. That is a failure even if dotnet test reported success.
if ($CheckInterlock -and $newFiles.Count -gt 0) {
    Write-Output 'FAILED: the interlock check wrote files, so the test ran when it had to skip.'
    if ($exitCode -eq 0) { $exitCode = 1 }
}

exit $exitCode
