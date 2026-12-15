$ErrorActionPreference = 'Stop'
$compare = Join-Path $PSScriptRoot 'Compare-UnityTestResults.ps1'
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null

function Write-Report([string]$Path, [object[]]$Cases) {
    $counts = @{ Passed = 0; Failed = 0; Skipped = 0; Inconclusive = 0 }
    $xml = [xml]'<test-run />'
    foreach ($case in $Cases) {
        $suite = $xml.CreateElement('test-suite')
        $suite.SetAttribute('type', 'Assembly')
        $suite.SetAttribute('name', $case.Assembly)
        $node = $xml.CreateElement('test-case')
        $node.SetAttribute('fullname', $case.Name)
        $node.SetAttribute('result', $case.Result)
        [void]$suite.AppendChild($node)
        [void]$xml.DocumentElement.AppendChild($suite)
        $counts[$case.Result]++
    }
    $xml.DocumentElement.SetAttribute('total', [string]$Cases.Count)
    foreach ($key in $counts.Keys) { $xml.DocumentElement.SetAttribute($key.ToLowerInvariant(), [string]$counts[$key]) }
    $xml.DocumentElement.SetAttribute('result', $(if ($counts.Failed -gt 0) { 'Failed' } else { 'Passed' }))
    $xml.Save($Path)
}
function Case([string]$Assembly, [string]$Name, [string]$Result = 'Passed') {
    [pscustomobject]@{ Assembly = $Assembly; Name = $Name; Result = $Result }
}
function Check([string]$Name, [object[]]$Cases, [bool]$ShouldPass, [string]$Map = '', [string]$ExpectedError = '') {
    Write-Report $current $Cases
    $errorText = ''
    try { & $compare -Baseline $baseline -Current $current -RenameMap $Map }
    catch { $errorText = $_.Exception.Message }
    $passed = $errorText -eq ''
    if ($passed -ne $ShouldPass -or ($ExpectedError -ne '' -and $errorText -notlike "*$ExpectedError*")) {
        throw "Unexpected result for $Name. Error: $errorText"
    }
    Write-Host "SELF-TEST PASS: $Name"
}
try {
    $baseline = Join-Path $temp 'baseline.xml'
    $current = Join-Path $temp 'current.xml'
    $map = Join-Path $temp 'renames.csv'
    $a = Case 'A.dll' 'OldFixture.Test'
    $b = Case 'B.dll' 'OldFixture.Test'
    $c = Case 'A.dll' 'OtherFixture.Test'
    Write-Report $baseline @($a, $a, $b, $c)
    Check 'complete with duplicate identity' @($a, $a, $b, $c) $true
    Check 'missing occurrence despite growth' @($a, $b, $c, (Case 'A.dll' 'New1'), (Case 'A.dll' 'New2')) $false '' 'verification failed'
    Check 'same fullname in another assembly cannot replace missing test' @($a, $a, $a, $c) $false '' 'verification failed'
    Check 'skipped' @($a, $a, $b, (Case 'A.dll' 'OtherFixture.Test' 'Skipped')) $false '' 'verification failed'
    Check 'failed' @($a, $a, $b, (Case 'A.dll' 'OtherFixture.Test' 'Failed')) $false '' 'verification failed'
    Check 'inconclusive' @($a, $a, $b, (Case 'A.dll' 'OtherFixture.Test' 'Inconclusive')) $false '' 'verification failed'
    Check 'empty' @() $false '' 'Empty test inventory'
    $renamed = Case 'C.dll' 'NewFixture.Test'
    Check 'unmapped rename' @($renamed, $renamed, $b, $c) $false '' 'verification failed'
    @('OldAssembly,OldFullName,NewAssembly,NewFullName', 'A.dll,OldFixture.Test,C.dll,NewFixture.Test') | Set-Content -LiteralPath $map -Encoding UTF8
    Check 'explicit assembly and fixture rename' @($renamed, $renamed, $b, $c) $true $map
    @('OldAssembly,OldFullName,NewAssembly,NewFullName', 'A.dll,OldFixture.Test,B.dll,OldFixture.Test') | Set-Content -LiteralPath $map -Encoding UTF8
    Check 'rename collision' @($a, $a, $b, $c) $false $map 'Multiple baseline identities'
    Write-Host 'All comparator self-tests passed.'
}
finally { Remove-Item -LiteralPath $temp -Recurse -Force }
