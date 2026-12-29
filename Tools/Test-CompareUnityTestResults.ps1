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
        $suite.SetAttribute('testcasecount', '1')
        $suite.SetAttribute('total', '1')
        $suite.SetAttribute('result', $case.Result)
        foreach ($outcome in $counts.Keys) {
            $suite.SetAttribute($outcome.ToLowerInvariant(), [string][int]($case.Result -eq $outcome))
        }
        $suite.InnerXml = '<properties><property name="platform" value="EditMode" /></properties>'
        $node = $xml.CreateElement('test-case')
        $node.SetAttribute('fullname', $case.Name)
        $node.SetAttribute('result', $case.Result)
        [void]$suite.AppendChild($node)
        [void]$xml.DocumentElement.AppendChild($suite)
        $counts[$case.Result]++
    }
    $xml.DocumentElement.SetAttribute('testcasecount', [string]$Cases.Count)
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
function Check-Report([string]$Name, [hashtable]$Options, [string]$ExpectedError = '', [scriptblock]$Edit = {}) {
    Write-Report $current @($a, $b)
    $report = [xml](Get-Content -LiteralPath $current -Raw -Encoding UTF8)
    $root = $report.DocumentElement
    $first = $root.FirstChild
    & $Edit
    $report.Save($current)
    $errorText = ''
    try { & $compare -Current $current @Options }
    catch { $errorText = $_.Exception.Message }
    if (($ExpectedError -eq '' -and $errorText) -or !$errorText.Contains($ExpectedError)) {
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
    Check 'case-sensitive identity' @($a, $a, $b, (Case 'A.dll' 'OtherFixture.test')) $false '' 'verification failed'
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

    $full = @{ Platform = 'EditMode'; RequireFullRun = $true; RequiredAssemblies = @('A.dll', 'B.dll') }
    $selected = @{ Platform = 'EditMode'; ExpectedCount = 2 }
    Check-Report 'standalone report with assemblies' $full
    Check-Report 'selected cases in a larger suite' $selected '' { $first.testcasecount = '10' }
    Check-Report 'incomplete full run' $full 'Incomplete or inconsistent' { $first.testcasecount = '10' }
    Check-Report 'more results than discovered' $selected 'Incomplete or inconsistent' { $first.testcasecount = '0' }
    Check-Report 'wrong selection count' @{ ExpectedCount = 3 } 'Expected 3 tests'
    Check-Report 'wrong platform' @{ Platform = 'PlayMode' } 'Wrong platform'
    Check-Report 'mixed platforms' $full 'Wrong platform' { $first.properties.property.value = 'PlayMode' }
    Check-Report 'missing platform' $full 'Missing Unity platform' {
        foreach ($suite in $root.ChildNodes) { [void]$suite.RemoveChild($suite.FirstChild) }
    }
    Check-Report 'missing assembly' @{ RequiredAssemblies = @('A.dll', 'C.dll') } 'Missing required assembly'
    Check-Report 'counter mismatch' $full 'Inconsistent counter' { $root.passed = '1' }
    Check-Report 'assembly counter mismatch' $full 'Inconsistent counter' { $first.passed = '0' }
    Check-Report 'invalid number' $full 'Missing or invalid counter' { $root.failed = '-0' }
    Check-Report 'missing number' $full 'Missing or invalid counter' { $root.RemoveAttribute('skipped') }
    Check-Report 'non-passing suite' $full 'Non-passing result' { $first.result = 'Failed' }
    Check-Report 'unknown case outcome' $full 'Unknown test result' { $first.LastChild.result = 'passed' }
    Check-Report 'failed case claiming success' $full 'Failure attached' { $first.LastChild.InnerXml = '<failure />' }
    Check-Report 'missing assembly ancestor' $full 'Test has no assembly' { $first.type = 'TestFixture' }
    Check-Report 'baseline required for rename map' @{ RenameMap = $map } 'RenameMap requires'
    Write-Host 'All comparator self-tests passed.'
}
finally {
    foreach ($file in @('baseline.xml', 'current.xml', 'renames.csv')) {
        [IO.File]::Delete((Join-Path $temp $file))
    }
    [IO.Directory]::Delete($temp)
}
