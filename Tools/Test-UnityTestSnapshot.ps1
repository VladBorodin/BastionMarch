$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'UnityTestSnapshot.ps1')

function Assert-Rejected([scriptblock]$Action, [string]$Message) {
    try { & $Action }
    catch { Write-Host "PASS: $Message"; return }
    throw "Expected rejection: $Message"
}

# Everything in this fixture is generated under a fresh directory, outside the project.
$id = 'BM-Sync-' + [Guid]::NewGuid().ToString('N')
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$fixture = (New-Item -ItemType Directory -Path (Join-Path $temp $id)).FullName
$source = Join-Path $fixture 'Working copy'
$copy = Join-Path $fixture 'Test copy'
$lock = $null
try {
    foreach ($dir in 'Assets\Empty','Assets\Old','Packages','ProjectSettings','Library','UserSettings','Logs') {
        [void][IO.Directory]::CreateDirectory("$source\$dir")
    }
    [IO.File]::WriteAllText("$source\Assets\Old\local.txt", 'new untracked')
    [IO.File]::WriteAllText("$source\Assets\sample.cs", 'first')
    [IO.File]::WriteAllText("$source\Library\foreign", 'must remain outside')
    [IO.File]::WriteAllText("$source\test.slnx", 'generated')
    [void][IO.Directory]::CreateDirectory("$fixture\Unmanaged")
    Assert-Rejected { Open-BMRunner $source "$fixture\Unmanaged" } 'unmanaged destination'
    $lock = Open-BMRunner $source $copy
    Assert-Rejected { Open-BMRunner $source $copy } 'second concurrent writer'
    $initial = Get-BMSnapshot $source
    Sync-BMSnapshot $source $copy $initial "$fixture\First"
    if ((Test-Path -LiteralPath "$copy\Library") -or (Test-Path -LiteralPath "$copy\Logs") -or
        (Test-Path -LiteralPath "$copy\UserSettings") -or (Test-Path -LiteralPath "$copy\test.slnx")) {
        throw 'Non-input files were copied'
    }

    [void][IO.Directory]::CreateDirectory("$copy\Library")
    [IO.File]::WriteAllText("$copy\Library\cache", 'warm')
    [IO.File]::WriteAllText("$copy\Assets\sample.cs", 'local copy')
    [IO.File]::WriteAllText("$copy\Assets\temporary.unity", 'Unity output')
    [IO.Directory]::Move("$source\Assets\Old", "$source\Assets\Renamed")
    [IO.File]::WriteAllText("$source\Assets\sample.cs", 'second')
    Assert-Rejected { Sync-BMSnapshot $source $copy $initial "$fixture\Changed" } 'changing source'
    $next = Get-BMSnapshot $source
    [void][IO.Directory]::CreateDirectory("$copy\Temp")
    [IO.File]::WriteAllText("$copy\Temp\UnityLockfile", 'locked')
    Assert-Rejected { Sync-BMSnapshot $source $copy $next "$fixture\Locked" } 'open test project'
    [IO.File]::Move("$copy\Temp\UnityLockfile", "$fixture\Closed")
    Sync-BMSnapshot $source $copy $next "$fixture\Second"
    Sync-BMSnapshot $source $copy $next "$fixture\NoChanges"
    if ([IO.File]::ReadAllText("$copy\Library\cache") -ne 'warm' -or
        [IO.File]::ReadAllText("$fixture\Second\Assets\sample.cs") -ne 'local copy' -or
        [IO.File]::ReadAllText("$fixture\Second\Assets\Old\local.txt") -ne 'new untracked' -or
        [IO.File]::ReadAllText("$fixture\Second\Assets\temporary.unity") -ne 'Unity output' -or
        (Test-Path -LiteralPath "$fixture\NoChanges") -or (Test-Path -LiteralPath "$source\Assets\temporary.unity")) {
        throw 'Cache, archive or one-way sync mismatch.'
    }
    Write-Host 'PASS: actual files, renames, cache reuse, archive, repeatability and source isolation'
}
finally {
    if ($lock) { $lock.Dispose() }
    if ((Resolve-Path -LiteralPath $fixture).ProviderPath -eq [IO.Path]::Combine($temp, $id)) {
        Remove-Item -LiteralPath $fixture -Recurse -Force
    }
}
