[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Baseline,
    [Parameter(Mandatory = $true)][string]$Current,
    [string]$RenameMap = ""
)

$ErrorActionPreference = 'Stop'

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
    $inventory = [System.Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
    $outcomes = @{ Passed = 0; Failed = 0; Skipped = 0; Inconclusive = 0 }
    foreach ($case in $cases) {
        $assembly = $case.SelectSingleNode("ancestor::test-suite[@type='Assembly'][1]")
        if ($null -eq $assembly) { throw "Test has no assembly: $($case.GetAttribute('fullname'))" }
        $key = Get-TestKey ($assembly.GetAttribute('name')) ($case.GetAttribute('fullname'))
        $result = $case.GetAttribute('result')
        if (-not $outcomes.ContainsKey($result)) { throw "Unknown test result '$result': $(Format-TestKey $key)" }
        $outcomes[$result]++
        if (-not $inventory.ContainsKey($key)) {
            $inventory.Add($key, @{ Total = 0; Passed = 0; Failed = 0; Skipped = 0; Inconclusive = 0 })
        }
        $inventory[$key].Total++
        $inventory[$key][$result]++
    }
    foreach ($field in @('total', 'passed', 'failed', 'skipped', 'inconclusive')) {
        $number = 0
        $expected = if ($field -eq 'total') { $cases.Count } else { $outcomes[$field] }
        if (-not [int]::TryParse($run.GetAttribute($field), [ref]$number) -or $number -ne $expected) {
            throw "Inconsistent root counter '$field' in $Path. Expected $expected from test cases."
        }
    }
    return [pscustomobject]@{ Entries = $inventory; Count = $cases.Count; Outcomes = $outcomes; Result = $run.GetAttribute('result') }
}

$before = Read-Inventory $Baseline
$after = Read-Inventory $Current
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
foreach ($old in $before.Entries.Keys) {
    $key = if ($renames.ContainsKey($old)) { $renames[$old] } else { $old }
    if ($expected.ContainsKey($key)) { throw "Multiple baseline identities map to $(Format-TestKey $key)" }
    $expected.Add($key, $before.Entries[$old])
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
    if ($entry.Total -gt $required) {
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

Write-Host "Baseline: $($before.Count), current: $($after.Count), added: $added, missing: $missing, explicit renames: $($renames.Count)"
Write-Host "Current outcomes: passed=$($after.Outcomes.Passed), failed=$($after.Outcomes.Failed), skipped=$($after.Outcomes.Skipped), inconclusive=$($after.Outcomes.Inconclusive)"
if ($issues.Count -gt 0) {
    foreach ($issue in $issues) { Write-Host $issue }
    throw "Test inventory verification failed ($($issues.Count) issue(s))."
}
Write-Host 'PASS: All baseline test occurrences are present and all current cases passed.'
