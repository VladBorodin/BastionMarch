# Windows PowerShell 5.1. Only the three Unity input trees take part in the snapshot.
function Assert-BMDirectory([string]$Path) {
    $attributes = [IO.File]::GetAttributes($Path)
    if (($attributes -band [IO.FileAttributes]::ReparsePoint) -or
        -not ($attributes -band [IO.FileAttributes]::Directory)) {
        throw "Expected a physical directory: $Path"
    }
}

function Open-BMRunner([string]$Source, [string]$Runner) {
    # Never adopt an existing unmarked directory, even if it looks like a Unity project.
    $state = Join-Path $Runner '.bastionmarch'
    $marker = Join-Path $state 'Source.txt'
    if (-not (Test-Path -LiteralPath $Runner)) {
        New-Item -ItemType Directory -Path $Runner -ErrorAction Stop | Out-Null
        New-Item -ItemType Directory -Path $state -ErrorAction Stop | Out-Null
        [IO.File]::WriteAllText($marker, $Source)
    }
    Assert-BMDirectory $Runner
    Assert-BMDirectory $state
    if ([IO.File]::ReadAllText($marker) -ne $Source -or (Test-Path -LiteralPath "$Runner\.git")) {
        throw "Not the managed test instance for $Source"
    }
    foreach ($item in [IO.Directory]::EnumerateFileSystemEntries($Runner)) {
        if ([IO.File]::GetAttributes($item) -band [IO.FileAttributes]::ReparsePoint) {
            throw "Link in test instance: $item"
        }
    }
    $lock = Join-Path $state 'Runner.lock'
    if ((Test-Path -LiteralPath $lock) -and
        ([IO.File]::GetAttributes($lock) -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected link: $lock"
    }
    return [IO.File]::Open($lock, 'OpenOrCreate', 'ReadWrite', 'None')
}

function Get-BMSnapshot([string]$Root, [switch]$AllowMissing) {
    $entries = [Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::Ordinal)
    $pending = [Collections.Generic.Stack[string]]::new()
    foreach ($name in 'Assets','Packages','ProjectSettings') {
        $path = Join-Path $Root $name
        if ($AllowMissing -and -not (Test-Path -LiteralPath $path)) { continue }
        Assert-BMDirectory $path
        $pending.Push($path)
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        while ($pending.Count) {
            $folder = $pending.Pop()
            $entries.Add($folder.Substring($Root.Length + 1), 'DIR')
            foreach ($path in [IO.Directory]::EnumerateFileSystemEntries($folder)) {
                $attributes = [IO.File]::GetAttributes($path)
                if ($attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw "Links in Unity inputs are not supported: $path"
                }
                if ($attributes -band [IO.FileAttributes]::Directory) {
                    $pending.Push($path)
                    continue
                }
                $inputFile = [IO.File]::OpenRead($path)
                try { $hash = [BitConverter]::ToString($sha.ComputeHash($inputFile)).Replace('-', '') }
                finally { $inputFile.Dispose() }
                $entries.Add($path.Substring($Root.Length + 1), $hash)
            }
        }
    }
    finally { $sha.Dispose() }
    return $entries
}

function Assert-BMSnapshot($Expected, [string]$Root) {
    $actual = Get-BMSnapshot $Root
    foreach ($key in $Expected.Keys) {
        if ($actual[$key] -cne $Expected[$key]) { throw "Snapshot mismatch: $Root\$key" }
    }
    if ($actual.Count -ne $Expected.Count) { throw "Extra entries in $Root since snapshot" }
}

function Sync-BMSnapshot([string]$Source, [string]$Runner, $Snapshot, [string]$Archive) {
    if (Test-Path -LiteralPath "$Runner\Temp\UnityLockfile") {
        throw "Test instance is open or locked. No sync: $Runner"
    }
    Assert-BMSnapshot $Snapshot $Source
    $before = Get-BMSnapshot $Runner -AllowMissing
    $moved = 0
    $copied = 0
    # Ordinal order visits a directory before its descendants. Preserve whole obsolete
    # directories, including unrecognised files, outside the Unity input trees.
    foreach ($key in $before.Keys) {
        if ($Snapshot[$key] -ceq $before[$key]) { continue }
        $old = [IO.Path]::Combine($Runner, $key)
        if (-not [IO.File]::Exists($old) -and -not [IO.Directory]::Exists($old)) { continue }
        $backup = [IO.Path]::Combine($Archive, $key)
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($backup))
        if ($before[$key] -eq 'DIR') { [IO.Directory]::Move($old, $backup) }
        else { [IO.File]::Move($old, $backup) }
        $moved++
    }
    foreach ($key in $Snapshot.Keys) {
        $dst = [IO.Path]::Combine($Runner, $key)
        if ($Snapshot[$key] -eq 'DIR') {
            [void][IO.Directory]::CreateDirectory($dst)
        }
        elseif ($before[$key] -cne $Snapshot[$key] -or -not [IO.File]::Exists($dst)) {
            [IO.File]::Copy([IO.Path]::Combine($Source, $key), $dst, $false)
            $copied++
        }
    }
    Assert-BMSnapshot $Snapshot $Runner
    Assert-BMSnapshot $Snapshot $Source
    Write-Host "Verified snapshot. Copied $copied files, archived $moved changed or obsolete entries."
}
