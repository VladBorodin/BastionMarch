# Windows PowerShell 5.1. See Docs/LocalUnityTesting_RU.md.
[CmdletBinding()]
param(
    [ValidateSet('All','EditMode','PlayMode')][string]$Platform = 'All',
    [string]$TestFilter,
    [ValidateRange(1,2147483647)][int]$ExpectedCount,
    [string]$BaselineDirectory,
    [string]$RenameMap,
    [switch]$PromoteBaseline,
    [switch]$InitializeBaseline,
    [switch]$SyncOnly,
    [string]$UnityExecutable
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'UnityTestSnapshot.ps1')
$compare = Join-Path $PSScriptRoot 'Compare-UnityTestResults.ps1'
$source = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
$runner = Join-Path (Split-Path -Parent $source) 'BastionMarch-TestRunner'
$state = Join-Path $runner '.bastionmarch'
$pointer = Join-Path $state 'Baseline.txt'
$runs = Join-Path $state 'Runs'

if ($source -eq $runner) { throw 'The source and test project must be distinct.' }
if ($PSBoundParameters.ContainsKey('TestFilter') -and
    ([string]::IsNullOrWhiteSpace($TestFilter) -or $TestFilter -match '["\r\n]')) {
    throw 'TestFilter must be a non-empty, single-line Unity filter without double quotes.'
}
if ($Platform -eq 'All' -and ($TestFilter -or $ExpectedCount)) {
    throw 'Choose a single -Platform for TestFilter or ExpectedCount.'
}
if ($TestFilter -and ($BaselineDirectory -or $RenameMap)) {
    throw 'Do not compare a filtered run with a full baseline.'
}
if (($PromoteBaseline -or $InitializeBaseline) -and ($Platform -ne 'All' -or $SyncOnly)) {
    throw 'Only both complete suites can become the regression baseline.'
}
if ($InitializeBaseline -and ($BaselineDirectory -or $PromoteBaseline -or $RenameMap)) {
    throw 'Use InitializeBaseline only when no previous reports exist.'
}
if ($SyncOnly -and ($TestFilter -or $ExpectedCount -or $BaselineDirectory -or $RenameMap)) {
    throw 'SyncOnly cannot be combined with test settings.'
}

if ($RenameMap -and $Platform -eq 'All' -and
    !(Test-Path -LiteralPath "$RenameMap\EditMode.csv" -PathType Leaf) -and
    !(Test-Path -LiteralPath "$RenameMap\PlayMode.csv" -PathType Leaf)) {
    throw 'With All, RenameMap must be a directory containing EditMode.csv or PlayMode.csv.'
}

function Get-BMEditor {
    $text = [IO.File]::ReadAllText("$source\ProjectSettings\ProjectVersion.txt")
    if ($text -notmatch 'm_EditorVersionWithRevision:\s*(\S+)\s+\(([a-f0-9]+)\)') {
        throw 'Missing Unity version and revision.'
    }
    $version = $Matches[1]
    $revision = $Matches[2]
    $exe = if ($UnityExecutable) { $UnityExecutable }
           else { "$env:ProgramFiles\Unity\Hub\Editor\$version\Editor\Unity.exe" }
    $item = Get-Item -LiteralPath $exe
    if ($item.VersionInfo.ProductVersion -ne ($version + '_' + $revision)) {
        throw "Expected Unity $version ($revision), found $($item.VersionInfo.ProductVersion)"
    }
    return $item.FullName
}

function Get-BMSharedReport {
    # The Unity Test Framework also writes to the editor's shared per-user report.
    $settings = [IO.File]::ReadAllText("$source\ProjectSettings\ProjectSettings.asset")
    $folder = Join-Path $env:USERPROFILE 'AppData\LocalLow'
    foreach ($field in 'companyName','productName') {
        if ($settings -notmatch ('(?m)^  ' + $field + ': ([\w -]+)\r?$')) {
            throw "Check shared Unity result location for $field before running."
        }
        $folder = Join-Path $folder $Matches[1]
    }
    return Join-Path $folder 'TestResults.xml'
}

function Invoke-BMTests([string]$Mode) {
    $xml = Join-Path $outputDir "$Mode.xml"
    $log = Join-Path $outputDir "$Mode.log"
    $command = '-batchmode -projectPath "{0}" -runTests -testPlatform {1} -testResults "{2}" -logFile "{3}"' -f $runner,$Mode,$xml,$log
    if ($Mode -eq 'EditMode') { $command += ' -nographics' }
    if ($TestFilter) { $command += ' -testFilter "' + $TestFilter + '"' }

    $check = @{ Current=$xml; Platform=$Mode }
    if ($ExpectedCount) { $check.ExpectedCount = $ExpectedCount }
    if (!$TestFilter) {
        $check.RequireFullRun = $true
        $check.RequiredAssemblies = if ($Mode -eq 'EditMode') {
            'BastionMarch.Simulation.EditModeTests.dll','BastionMarch.Presentation.EditModeTests.dll'
        } else { 'BastionMarch.Presentation.PlayModeTests.dll' }
        if ($BaselineDirectory) {
            $check.Baseline = (Get-Item -LiteralPath "$BaselineDirectory\$Mode.xml").FullName
        }
        if ($RenameMap) {
            $map = if ($Platform -eq 'All') { Join-Path $RenameMap "$Mode.csv" } else { $RenameMap }
            if ($Platform -ne 'All' -or (Test-Path -LiteralPath $map -PathType Leaf)) {
                $check.RenameMap = Join-Path $outputDir "$Mode.renames.csv"
                [IO.File]::Copy((Get-Item -LiteralPath $map).FullName, $check.RenameMap)
            }
        }
    }
    $shared = Get-BMSharedReport
    $previous = Join-Path $outputDir "$Mode.previous.xml"
    if (Test-Path -LiteralPath $shared) { [IO.File]::Copy($shared, $previous) }
    $started = Get-Date
    Write-Host "Running $Mode via $editor $command"
    try {
        $process = Start-Process -FilePath $editor -ArgumentList $command -WorkingDirectory $runner -WindowStyle Hidden -PassThru
        $process.WaitForExit()
        $exitCode = $process.ExitCode
    }
    finally {
        # Only restore when our own XML is still the exact content at the shared path.
        if ([IO.File]::Exists($previous) -and [IO.File]::Exists($xml) -and [IO.File]::Exists($shared) -and
            (Get-FileHash -LiteralPath $shared).Hash -eq (Get-FileHash -LiteralPath $xml).Hash) {
            [IO.File]::Copy($previous, $shared, $true)
        }
    }

    $result = [ordered]@{
        platform=$Mode; arguments=$command; started=$started.ToString('o')
        seconds=[math]::Round(((Get-Date) - $started).TotalSeconds,1)
        exitCode=$exitCode; verified=$false
    }
    $record.results += $result
    if (![IO.File]::Exists($log)) { throw "No Unity log. Exit $exitCode. See $outputDir" }
    $lines = [IO.File]::ReadAllLines($log)
    $fatal = '(^|[\\/])Assets[\\/].*: error CS[0-9]+|Scripts have compiler errors|^[\w.]+Exception:|^Unhandled exception|^Shader error'
    $diagnostics = @($lines -match "$fatal|: (error|warning) CS[0-9]+|Test run completed|Tundra build (failed|success)")
    [IO.File]::WriteAllLines("$outputDir\$Mode.diagnostics.txt", [string[]]$diagnostics)
    if (![IO.File]::Exists($xml)) {
        throw "Unity did not complete successfully. Exit $exitCode. See $log and $xml"
    }
    # Keep failing test identities even when Unity also signalled a nonzero exit.
    & $compare @check 6>&1 | Tee-Object -FilePath "$outputDir\$Mode.validation.txt" | Out-Host
    if ($exitCode -ne 0 -or ($diagnostics -match $fatal) -or
        !($diagnostics -match 'Test run completed\. Exiting with code 0')) {
        throw "Unity exit $exitCode, error in log or missing completion record. See $log"
    }
    $document = [Xml.XmlDocument]::new()
    $document.XmlResolver = $null
    $document.Load($xml)
    $result.passed = [int]$document.DocumentElement.GetAttribute('passed')
    $result.verified = $true
}

$head = git --no-optional-locks -C $source rev-parse --verify HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot determine Git revision.' }
$id = (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $head.Substring(0,7)
$outputDir = Join-Path $runs $id
$lock = Open-BMRunner $source $runner
try {
    if (Test-Path -LiteralPath $runs) { Assert-BMDirectory $runs }
    if (Test-Path -LiteralPath $pointer) {
        if ($InitializeBaseline) { throw 'A baseline is already registered.' }
        if ($PromoteBaseline -and $BaselineDirectory) {
            throw 'Compare with the active baseline before promoting. Omit -BaselineDirectory.'
        }
        if ([IO.File]::GetAttributes($pointer) -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Unexpected link at baseline pointer.'
        }
        if (!$BaselineDirectory -and !$TestFilter -and !$SyncOnly) {
            $saved = [IO.File]::ReadAllText($pointer).Trim()
            if ($saved -notmatch '^\d{8}-\d{6}-\d{3}-[a-f0-9]{7}$') { throw 'Invalid baseline run ID.' }
            $BaselineDirectory = Join-Path $runs $saved
        }
    }
    if ($BaselineDirectory) {
        $BaselineDirectory = (Resolve-Path -LiteralPath $BaselineDirectory).ProviderPath
    }
    elseif (!$InitializeBaseline -and !$TestFilter -and !$SyncOnly) {
        throw 'Full runs require a baseline. Supply -BaselineDirectory or explicitly use -InitializeBaseline once.'
    }

    New-Item -ItemType Directory -Path $outputDir -ErrorAction Stop | Out-Null
    Write-Host "Reports: $outputDir"
    $snapshot = Get-BMSnapshot $source
    $manifest = Join-Path $outputDir 'Snapshot.sha256'
    $snapshot.GetEnumerator() | ForEach-Object { "$($_.Value)  $($_.Key)" } | Set-Content -LiteralPath $manifest -Encoding UTF8
    $status = @(git --no-optional-locks -C $source status --porcelain=v2 --branch --untracked-files=all)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read Git status.' }
    $record = [ordered]@{
        head=$head; gitStatus=$status; snapshot=(Get-FileHash -LiteralPath $manifest).Hash
        project=$runner; baseline=$BaselineDirectory; filter=$TestFilter; results=@(); status='Failed'
    }
    try {
        Sync-BMSnapshot $source $runner $snapshot "$outputDir\Before"
        if ($SyncOnly) {
            $record.status = 'Synced'
        } else {
            $editor = Get-BMEditor
            $record.editor = (Get-Item -LiteralPath $editor).VersionInfo.ProductVersion
            $modes = if ($Platform -eq 'All') { 'EditMode','PlayMode' } else { $Platform }
            foreach ($mode in $modes) {
                try { Invoke-BMTests $mode }
                finally {
                    # A second suite must start with the same inputs, including TMP assets.
                    Sync-BMSnapshot $source $runner $snapshot "$outputDir\After-$mode"
                }
            }
            if ($head -ne (git --no-optional-locks -C $source rev-parse HEAD)) {
                throw 'Git revision changed while testing.'
            }
            if ($PromoteBaseline -or $InitializeBaseline) {
                if ($record.results.Count -ne 2 -or $record.results.verified -contains $false) {
                    throw 'Both complete reports must pass validation.'
                }
                $newPointer = Join-Path $outputDir 'Baseline.new'
                [IO.File]::WriteAllText($newPointer, $id)
                if (Test-Path -LiteralPath $pointer) {
                    [IO.File]::Replace($newPointer, $pointer, "$outputDir\PreviousBaseline.txt")
                } else { [IO.File]::Move($newPointer, $pointer) }
                Write-Host "Regression baseline: $id"
            }
            $record.status = 'Passed'
        }
    }
    catch {
        $record.error = $_.Exception.Message
        throw
    }
    finally {
        $record | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$outputDir\Run.json" -Encoding UTF8
    }
}
finally { $lock.Dispose() }
