# A filtered run needs only -Current and -Platform. For a full regression run,
# also supply -RequireFullRun, -RequiredAssemblies and the previous -Baseline.
[CmdletBinding()]
param(
    [string]$Baseline = "",
    [Parameter(Mandatory = $true)][string]$Current,
    [string]$RenameMap = "",
    [ValidateSet('EditMode', 'PlayMode')][string]$Platform,
    [ValidateRange(1, 2147483647)][int]$ExpectedCount,
    [string[]]$RequiredAssemblies = @(),
    [switch]$RequireFullRun
)

$ErrorActionPreference = 'Stop'
if ($RenameMap -and !$Baseline) { throw 'RenameMap requires a baseline.' }

# XML cannot contain NUL, so assembly and fullname cannot collide at this boundary.
function Get-TestKey([string]$Assembly, [string]$FullName) {
    if ([string]::IsNullOrWhiteSpace($Assembly) -or [string]::IsNullOrWhiteSpace($FullName)) {
        throw 'A test identity requires both assembly and fullname.'
    }
    return $Assembly + [char]0 + $FullName
}

function Format-TestKey([string]$Key) {
    return $Key.Replace([string][char]0, ' :: ')
}

function Read-Counter($Node, [string]$Field) {
    $number = 0
    if (![int]::TryParse($Node.GetAttribute($Field), [Globalization.NumberStyles]::None,
            [Globalization.CultureInfo]::InvariantCulture, [ref]$number)) {
        throw "Missing or invalid counter '$Field' on $($Node.LocalName) '$($Node.GetAttribute('name'))'."
    }
    return $number
}

function Assert-Counters($Node, $Cases, $Outcomes) {
    $label = "$($Node.LocalName) '$($Node.GetAttribute('name'))'"
    foreach ($field in @('total', 'passed', 'failed', 'skipped', 'inconclusive')) {
        $expected = if ($field -eq 'total') { $Cases.Count } else { $Outcomes[$field] }
        if ((Read-Counter $Node $field) -ne $expected) {
            throw "Inconsistent counter '$field' on $label. Expected $expected from test cases."
        }
    }
    # Unity retains the discovery count on suites even when -testFilter selects a subset.
    if ($Platform -or $RequireFullRun -or $Node.HasAttribute('testcasecount')) {
        $discovered = Read-Counter $Node 'testcasecount'
        if ($discovered -lt $Cases.Count -or ($RequireFullRun -and $discovered -ne $Cases.Count)) {
            throw "Incomplete or inconsistent $label. Discovered $discovered, ran $($Cases.Count)."
        }
    }
    if ($Outcomes.Passed -eq $Cases.Count -and $Node.GetAttribute('result') -cne 'Passed') {
        throw "Non-passing result on $label despite passing cases."
    }
}

function Read-Inventory([string]$Path) {
    $resolvedPath = (Resolve-Path -LiteralPath $Path).ProviderPath
    $settings = [System.Xml.XmlReaderSettings]::new()
    $settings.DtdProcessing = [System.Xml.DtdProcessing]::Prohibit
    $settings.XmlResolver = $null
    $reader = [System.Xml.XmlReader]::Create($resolvedPath, $settings)
    try {
        $xml = [System.Xml.XmlDocument]::new()
        $xml.XmlResolver = $null
        $xml.Load($reader)
    }
    finally { $reader.Dispose() }
    $run = $xml.SelectSingleNode('/test-run')
    if ($null -eq $run) { throw "Invalid NUnit report: $Path" }
    $cases = $run.SelectNodes('.//test-case')
    if ($cases.Count -eq 0) { throw "Empty test inventory: $Path" }
    $modes = $run.SelectNodes(".//test-suite/properties/property[@name='platform']")
    if ($Platform -and !$run.SelectSingleNode("test-suite/properties/property[@name='platform']")) {
        throw "Missing Unity platform in $Path."
    }
    $mode = if ($Platform) { $Platform } elseif ($modes.Count) { $modes[0].GetAttribute('value') }
    foreach ($property in $modes) {
        if ($property.GetAttribute('value') -ne $mode) {
            throw "Wrong platform in $Path. Expected $mode, found $($property.GetAttribute('value'))."
        }
    }
    if ($run.SelectSingleNode("descendant-or-self::*[@result='Passed']/failure")) {
        throw "Failure attached to a passing result in $Path."
    }
    $inventory = [System.Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
    $assemblies = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $outcomes = @{ Passed = 0; Failed = 0; Skipped = 0; Inconclusive = 0 }
    foreach ($case in $cases) {
        $assembly = $case.SelectSingleNode("ancestor::test-suite[@type='Assembly'][1]")
        if ($null -eq $assembly) { throw "Test has no assembly: $($case.GetAttribute('fullname'))" }
        $key = Get-TestKey ($assembly.GetAttribute('name')) ($case.GetAttribute('fullname'))
        [void]$assemblies.Add($assembly.GetAttribute('name'))
        $result = $case.GetAttribute('result')
        if ($result -cnotin $outcomes.Keys) { throw "Unknown test result '$result': $(Format-TestKey $key)" }
        $outcomes[$result]++
        if (-not $inventory.ContainsKey($key)) {
            $inventory.Add($key, @{ Total = 0; Passed = 0; Failed = 0; Skipped = 0; Inconclusive = 0 })
        }
        $inventory[$key].Total++
        $inventory[$key][$result]++
    }
    Assert-Counters $run $cases $outcomes
    if ($Platform -or $RequireFullRun) {
        foreach ($suite in $run.SelectNodes('.//test-suite')) {
            $suiteCases = $suite.SelectNodes('.//test-case')
            $suiteOutcomes = @{}
            foreach ($result in $outcomes.Keys) {
                $suiteOutcomes[$result] = $suite.SelectNodes(".//test-case[@result='$result']").Count
            }
            Assert-Counters $suite $suiteCases $suiteOutcomes
        }
    }
    return [pscustomobject]@{
        Entries = $inventory; Count = $cases.Count; Outcomes = $outcomes; Result = $run.GetAttribute('result')
        Assemblies = $assemblies; Platform = $mode
    }
}

$after = Read-Inventory $Current
if ($ExpectedCount -and $after.Count -ne $ExpectedCount) {
    throw "Expected $ExpectedCount tests, found $($after.Count)."
}
foreach ($name in $RequiredAssemblies) {
    if (!$after.Assemblies.Contains($name)) { throw "Missing required assembly: $name" }
}
$before = if ($Baseline) { Read-Inventory $Baseline }
if ($before -and $before.Platform -and $after.Platform -and $before.Platform -ne $after.Platform) {
    throw 'Baseline and current report have different platforms.'
}
if ($before -and $before.Outcomes.Passed -ne $before.Count) {
    throw "Non-passing baseline: $Baseline"
}
$renames = [System.Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
if ($RenameMap -ne '') {
    foreach ($row in (Import-Csv -LiteralPath $RenameMap)) {
        $old = Get-TestKey $row.OldAssembly $row.OldFullName
        $new = Get-TestKey $row.NewAssembly $row.NewFullName
        if (-not $before.Entries.ContainsKey($old)) { throw "Unknown baseline mapping: $(Format-TestKey $old)" }
        if (-not $after.Entries.ContainsKey($new)) { throw "Unknown current mapping: $(Format-TestKey $new)" }
        if ($renames.ContainsKey($old)) { throw "Duplicate rename source: $(Format-TestKey $old)" }
        $renames.Add($old, $new)
    }
}

$expected = [System.Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
if ($before) {
    foreach ($old in $before.Entries.Keys) {
        $key = if ($renames.ContainsKey($old)) { $renames[$old] } else { $old }
        if ($expected.ContainsKey($key)) { throw "Multiple baseline identities map to $(Format-TestKey $key)" }
        $expected.Add($key, $before.Entries[$old])
    }
}

$issues = [System.Collections.Generic.List[string]]::new()
$missing = 0
$added = 0
foreach ($key in $expected.Keys) {
    $required = $expected[$key].Total
    $present = if ($after.Entries.ContainsKey($key)) { $after.Entries[$key].Total } else { 0 }
    if ($present -lt $required) {
        $missing += $required - $present
        $issues.Add("MISSING: $(Format-TestKey $key) ($present/$required)")
    }
}
foreach ($key in $after.Entries.Keys) {
    $entry = $after.Entries[$key]
    $required = if ($expected.ContainsKey($key)) { $expected[$key].Total } else { 0 }
    if ($before -and $entry.Total -gt $required) {
        $added += $entry.Total - $required
        Write-Host "ADDED: $(Format-TestKey $key) (+$($entry.Total - $required))"
    }
    foreach ($outcome in @('Failed', 'Skipped', 'Inconclusive')) {
        if ($entry[$outcome] -gt 0) {
            $issues.Add("${outcome}: $(Format-TestKey $key) ($($entry[$outcome]))")
        }
    }
}
if ($after.Result -ne 'Passed') { $issues.Add("Current run result: $($after.Result)") }

if ($before) {
    Write-Host "Baseline: $($before.Count), current: $($after.Count), added: $added, missing: $missing, explicit renames: $($renames.Count)"
}
Write-Host "Current outcomes: passed=$($after.Outcomes.Passed), failed=$($after.Outcomes.Failed), skipped=$($after.Outcomes.Skipped), inconclusive=$($after.Outcomes.Inconclusive)"
if ($issues.Count -gt 0) {
    foreach ($issue in $issues) { Write-Host $issue }
    throw "Test inventory verification failed ($($issues.Count) issue(s))."
}
if ($before) { Write-Host 'PASS: All baseline test occurrences are present and all current cases passed.' }
else { Write-Host 'PASS: All current cases passed.' }
