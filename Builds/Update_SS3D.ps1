#requires -Version 5.1
param([switch]$CheckOnly, [int]$WaitPid = 0, [switch]$Restart)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2
# The project's GitHub repository. Change it with Tools/updater/set_project_repo.py, never by hand.
$Repo = 'SpaceStation3D/SS3D'
# How long a move keeps retrying while another program has the file or folder open.
$MoveRetrySeconds = 15

function Get-SS3DRelease {
    # Only owner-promoted stable releases belong on the tester update channel.
    $headers = @{ 'User-Agent' = 'SS3D-Updater'; Accept = 'application/vnd.github+json' }
    $releases = @()
    for ($page = 1; ; $page++) {
        # Windows PowerShell 5.1 emits a JSON array as ONE pipeline object, so @(Invoke-RestMethod ...)
        # would nest it (one item: the whole page). Assigning first unrolls it in 5.1 and 7 alike.
        $response = Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases?per_page=100&page=$page" -Headers $headers -TimeoutSec 30 -UseBasicParsing
        $batch = @($response)
        $releases += $batch
        if ($batch.Count -lt 100) { break }
    }
    $latest = $releases | Where-Object {
        -not $_.draft -and -not $_.prerelease -and $_.tag_name -cmatch '^v[0-9]+\.[0-9]+\.[0-9]+$'
    } | Sort-Object { [version]$_.tag_name.Substring(1) } -Descending | Select-Object -First 1
    if (-not $latest) { throw 'No stable numbered release is available. Try again after a release is promoted.' }
    return $latest
}

function Assert-SS3DClosed {
    # Check again immediately before the swap, in case it started during download.
    if (Get-Process -Name SS3D -ErrorAction SilentlyContinue) {
        throw 'Close all SS3D game windows before updating. No game process was stopped.'
    }
}

function Wait-SS3DExit([int]$ProcessId, [int]$TimeoutSeconds = 60) {
    # The in-game Update button quits the game; wait for it before the closed check.
    $process = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
    if (-not $process) { return }
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        throw 'The game did not close within a minute. Close it and run the updater again.'
    }
}

function Start-SS3DGame([string]$Root) {
    # No arguments: the game opens its main menu.
    $game = Join-Path $Root 'Game'
    Start-Process -FilePath (Join-Path $game 'SS3D.exe') -WorkingDirectory $game
}

function Assert-SS3DPathLength([string[]]$Names, [string[]]$Roots) {
    # Windows PowerShell 5.1 (.NET Framework) cannot create a file path over 259 characters or a
    # folder path over 247 (MAX_PATH), and reports it as "Could not find a part of the path".
    # $Names are '/'-separated paths relative to each root; a trailing '/' marks a folder.
    $excess = 0
    foreach ($root in $Roots) {
        $base = [IO.Path]::GetFullPath($root).TrimEnd('\', '/').Length + 1
        foreach ($name in $Names) {
            if (-not $name) { continue }
            if ($name.EndsWith('/')) {
                $excess = [Math]::Max($excess, $base + $name.Length - 1 - 247)
            } else {
                $excess = [Math]::Max($excess, $base + $name.Length - 259)
                $slash = $name.LastIndexOf('/')
                if ($slash -gt 0) { $excess = [Math]::Max($excess, $base + $slash - 247) }
            }
        }
    }
    if ($excess -gt 0) {
        throw ("The SS3D folder's path is too long for Windows to unpack this update ($excess character(s) over the limit). " +
            'Move the whole SS3D folder somewhere shorter, such as C:\SS3D, then run the updater again. ' +
            'Your installation has not been changed.')
    }
}

function Expand-SS3DRelease([string]$Zip, [string]$Destination, [string]$Tag, [string[]]$AlsoUnder = @()) {
    # $AlsoUnder: other folders the release will later live under (e.g. the backup), checked for length too.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($Zip)
    try {
        $prefix = "SS3D-Windows-$Tag/"
        $relative = New-Object System.Collections.Generic.List[string]
        # Validate ALL paths before extraction; Windows treats backslashes as separators too.
        foreach ($entry in $archive.Entries) {
            $name = $entry.FullName.Replace('\', '/')
            if (-not $name.StartsWith($prefix, [StringComparison]::Ordinal) -or
                $name.Contains(':') -or $name -match '(^|/)\.\.?(/|$)' -or
                $name -match '[\x00-\x1f]' -or $name -match '[. ](/|$)') {
                throw "Unsafe or unexpected archive path: $name"
            }
            $relative.Add($name.Substring($prefix.Length))
        }
        Assert-SS3DPathLength $relative.ToArray() (@(Join-Path $Destination "SS3D-Windows-$Tag") + $AlsoUnder)
    } finally { $archive.Dispose() }
    [IO.Compression.ZipFile]::ExtractToDirectory($Zip, $Destination)
    $root = Join-Path $Destination "SS3D-Windows-$Tag"
    foreach ($required in @('Game/SS3D.exe', 'Game/UnityPlayer.dll', 'Game/SS3D_Data/globalgamemanagers',
            'Game/Config/permissions.txt', 'Game/Config/network.json',
            'Game/Data/Maps/Official/official.json', 'README.txt', 'TESTERS.md', 'Update_SS3D.ps1')) {
        if (-not (Test-Path -LiteralPath (Join-Path $root $required) -PathType Leaf)) {
            throw "Incomplete Windows release: missing $required"
        }
    }
    return $root
}

function Get-SS3DMapHashes([string]$Root) {
    $hashes = @{}
    $manifest = Join-Path $Root '.ss3d-release.json'
    if (Test-Path -LiteralPath $manifest) {
        $metadata = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
        foreach ($property in $metadata.defaults.PSObject.Properties) {
            $hashes[$property.Name] = $property.Value
        }
    }
    return $hashes
}

function Get-SS3DLocalCopyName([string]$Relative, [string]$OldRoot, [string]$NewRoot) {
    # A free "<map> (local copy).json" beside the shipped map, unused in both installations.
    $extension = [IO.Path]::GetExtension($Relative)
    $stem = $Relative.Substring(0, $Relative.Length - $extension.Length)
    $number = 1
    while ($true) {
        $suffix = if ($number -eq 1) { 'local copy' } else { "local copy $number" }
        $candidate = "$stem ($suffix)$extension"
        if (-not (Test-Path -LiteralPath (Join-Path $OldRoot $candidate)) -and
            -not (Test-Path -LiteralPath (Join-Path $NewRoot $candidate))) { return $candidate }
        $number++
    }
}

# Official maps live here, replaced whole by each release. official.json lists the sha256 of every revision of every
# official map, so a copy of one left in a user folder can be recognised (2026-12_map-lifecycle.md, Updater rules).
$OfficialMaps = 'Game/Data/Maps/Official'

# Adds to $Into the names (file stems and ids) of every official map in $Root's official.json, current or retired, and
# the sha256 of every revision of them. PowerShell hashtables ignore case, matching Get-FileHash's upper-case hex.
function Add-SS3DOfficialMaps([string]$Root, [hashtable]$Into) {
    $path = Join-Path $Root "$OfficialMaps/official.json"
    if (-not (Test-Path -LiteralPath $path)) { return }
    try { $official = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json } catch { return }
    foreach ($entry in @($official.maps)) {
        # Retired maps have no file or sha256, and strict mode throws on reading a missing property.
        $value = @{ id = $null; file = $null; sha256 = $null; revisions = @() }
        foreach ($property in $entry.PSObject.Properties) { $value[$property.Name] = $property.Value }
        foreach ($name in @($value.id, [IO.Path]::GetFileNameWithoutExtension([string]$value.file))) {
            if ($name -is [string] -and $name) { $Into.Names[$name] = $true }
        }
        foreach ($hash in @($value.sha256) + @($value.revisions)) {
            if ($hash -is [string] -and $hash) { $Into.Hashes[$hash] = $true }
        }
    }
}

# An untouched copy of an official map: named like one (a "(local copy)" too) and byte-identical to a revision of one.
# Only bytes a release shipped match; a map saved in the game never does, and a copy renamed by hand is kept.
function Test-SS3DOfficialCopy([string]$Relative, [string]$Path, [hashtable]$Official) {
    if (-not ($Relative.StartsWith('Game/Data/StationTemplates/', [StringComparison]::OrdinalIgnoreCase) -or
            $Relative.StartsWith('Game/Data/Tilemaps/', [StringComparison]::OrdinalIgnoreCase))) { return $false }
    $stem = [IO.Path]::GetFileNameWithoutExtension($Relative) -replace ' \(local copy( [0-9]+)?\)$', ''
    return $Official.Names.ContainsKey($stem) -and
        $Official.Hashes.ContainsKey((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash)
}

# Carries local files into the new release. Outputs Map and Copy (its new name) for each map moved aside, and Dropped
# for each untouched copy of an official map left behind.
function Copy-SS3DLocalData([string]$OldRoot, [string]$NewRoot) {
    $defaults = Get-SS3DMapHashes $OldRoot
    $shipped = Get-SS3DMapHashes $NewRoot
    $official = @{ Names = @{}; Hashes = @{} }
    Add-SS3DOfficialMaps $NewRoot $official
    Add-SS3DOfficialMaps $OldRoot $official
    foreach ($folder in @('Game/Config', 'Game/Data', 'Game/Logs')) {
        $source = Join-Path $OldRoot $folder
        if (-not (Test-Path -LiteralPath $source)) { continue }
        # Never follow junctions/symlinks out of the installation.
        $entries = @(Get-Item -LiteralPath $source) + @(Get-ChildItem -LiteralPath $source -Recurse -Force)
        if ($entries | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) {
            throw "Remove links/junctions from $folder before updating."
        }
        foreach ($file in $entries | Where-Object { -not $_.PSIsContainer }) {
            $relative = $folder + '/' + $file.FullName.Substring($source.Length + 1).Replace('\', '/')
            # The new release's official folder replaces this one whole.
            if ($relative.StartsWith("$OfficialMaps/", [StringComparison]::OrdinalIgnoreCase)) { continue }
            # Refresh unmodified shipped maps. Preserve custom/modified maps, including name collisions.
            if ($defaults.ContainsKey($relative) -and
                (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -eq $defaults[$relative]) {
                continue
            }
            # An untouched official copy is no one's work: the official folder has the map.
            if (Test-SS3DOfficialCopy $relative $file.FullName $official) {
                [pscustomobject]@{ Dropped = $relative }
                continue
            }
            # A bundled name always holds the bundled map; otherwise one local edit would hide
            # every later version of it. The local map moves aside under its own name.
            if ($shipped.ContainsKey($relative)) {
                if ((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -eq $shipped[$relative]) { continue }
                $aside = Get-SS3DLocalCopyName $relative $OldRoot $NewRoot
                [pscustomobject]@{ Map = $relative; Copy = $aside }
                $relative = $aside
            }
            $target = Join-Path $NewRoot $relative
            New-Item -ItemType Directory -Path (Split-Path $target -Parent) -Force | Out-Null
            Copy-Item -LiteralPath $file.FullName -Destination $target -Force
        }
    }
}

function Get-SS3DFolderPrograms([string]$Folder) {
    # Names of programs running from inside $Folder, such as a leftover UnityCrashHandler64.
    $prefix = [IO.Path]::GetFullPath($Folder).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    $names = foreach ($process in @(Get-Process)) {
        # Windows hides the path of protected processes.
        try { $path = $process.Path } catch { $path = $null }
        if ($path -and $path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { $process.ProcessName }
    }
    return @($names | Sort-Object -Unique)
}

function Move-SS3DPath([string]$From, [string]$To) {
    # All or nothing. Never use Move-Item for this: when Windows refuses to move a folder, Windows
    # PowerShell 5.1 moves its files one by one instead, and a busy file leaves Game split in two.
    if (Test-Path -LiteralPath $From -PathType Container) { [IO.Directory]::Move($From, $To) }
    else { [IO.File]::Move($From, $To) }
}

function Move-SS3DItem([string]$From, [string]$To) {
    # Windows refuses to move a folder while a program works in it or has a file in it open. Virus scanners and closing programs let go within seconds, so retry before giving up.
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $waiting = $false
    while ($true) {
        try {
            Move-SS3DPath $From $To
            return
        } catch {
            $reason = $_.Exception.GetBaseException()
            # Access denied, sharing violation, lock violation. Anything else won't clear by waiting.
            if ($reason.HResult -notin 0x80070005, 0x80070020, 0x80070021) { throw $reason }
        }
        $name = Split-Path $From -Leaf
        if ($timer.Elapsed.TotalSeconds -ge $MoveRetrySeconds) {
            $programs = @(Get-SS3DFolderPrograms $From)
            $running = if ($programs.Count) { " Still running from it: $($programs -join ', ')." } else { '' }
            throw ("Windows would not move '$name', most likely because another program is using it.$running " +
                'Close any File Explorer windows, terminals and editors open in the SS3D folder. ' +
                "If that does not help, restart the computer. ($($reason.Message))")
        }
        if (-not $waiting) {
            Write-Host "Waiting for another program to stop using '$name'..."
            $waiting = $true
        }
        Start-Sleep -Milliseconds 500
    }
}

function Install-SS3DRelease([string]$Root, [string]$NewRoot, [string]$Backup) {
    # Update_SS3D.ps1 replaces itself so updater fixes reach existing installs; PowerShell has already
    # read it. Update_SS3D.bat is NOT replaced: cmd reads a running batch file line by line.
    $managed = @('Game', 'README.txt', 'TESTERS.md', 'Update_SS3D.ps1', '.ss3d-release.json')
    # Launch scripts from releases before the main menu replaced them; moved into the backup, not reinstalled.
    $retired = @('Start_SS3D_Host.bat', 'Start_SS3D_Client.bat')
    $saved = @()
    $installed = @()
    New-Item -ItemType Directory -Path $Backup | Out-Null
    try {
        foreach ($name in $retired) {
            $old = Join-Path $Root $name
            if (Test-Path -LiteralPath $old) {
                Move-SS3DItem $old (Join-Path $Backup $name)
                $saved += $name
            }
        }
        foreach ($name in $managed) {
            $old = Join-Path $Root $name
            if (Test-Path -LiteralPath $old) {
                Move-SS3DItem $old (Join-Path $Backup $name)
                $saved += $name
            }
            Move-SS3DItem (Join-Path $NewRoot $name) $old
            $installed += $name
        }
    } catch {
        $failure = $_
        # Keep failed payload in staging; restore the original files without deleting user data.
        try {
            foreach ($name in $installed) {
                Move-SS3DItem (Join-Path $Root $name) (Join-Path $NewRoot $name)
            }
            foreach ($name in $saved) {
                Move-SS3DItem (Join-Path $Backup $name) (Join-Path $Root $name)
            }
        } catch {
            throw ("$($_.Exception.Message) The update stopped partway and your previous version could not be put back. " +
                "Then move everything in '$Backup' back into '$Root', replacing what is there.")
        }
        # Everything is back. Removing the empty backup tells Update-SS3D that staging can go too;
        # Delete refuses a folder that still holds files.
        try { [IO.Directory]::Delete($Backup) } catch { Write-Host "Could not remove the empty folder $Backup" }
        throw "$($failure.Exception.Message) Your installation has not been changed; you can run the updater again."
    }
}

function Remove-SS3DOldBackups([string]$Backups, [string]$Keep) {
    # Keep only the backup just made (the previous version); older ones add up to GBs.
    $removed = 0
    # $Keep may mix / and \; GetFullPath normalizes both sides before comparing.
    $Keep = [IO.Path]::GetFullPath($Keep).TrimEnd('\', '/')
    foreach ($old in @(Get-ChildItem -LiteralPath $Backups -Directory -Force)) {
        if ([IO.Path]::GetFullPath($old.FullName).TrimEnd('\', '/') -eq $Keep -or
            ($old.Attributes -band [IO.FileAttributes]::ReparsePoint)) { continue }
        Remove-Item -LiteralPath $old.FullName -Recurse -Force -ErrorAction SilentlyContinue
        if (-not (Test-Path -LiteralPath $old.FullName)) { $removed++ }
    }
    return $removed
}

function Remove-SS3DOldStaging([string]$Root) {
    # Earlier updaters left the whole download behind when the swap failed.
    foreach ($old in @(Get-ChildItem -LiteralPath $Root -Directory -Force)) {
        if ($old.Name -notmatch '^\.ss3d-update-[0-9a-f]{8,32}$' -or
            ($old.Attributes -band [IO.FileAttributes]::ReparsePoint)) { continue }
        Remove-Item -LiteralPath $old.FullName -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Update-SS3D([string]$Root, [switch]$CheckOnly) {
    if (-not (Test-Path -LiteralPath (Join-Path $Root 'Game/SS3D.exe') -PathType Leaf)) {
        throw 'Keep the updater beside the Game folder in an extracted Windows release.'
    }
    Assert-SS3DClosed
    $lock = $null
    $stage = $null
    $backup = $null
    $complete = $false
    try {
        # The file remains as an inert lock marker; FileShare.None is the actual lock.
        $lock = [IO.File]::Open((Join-Path $Root '.ss3d-update.lock'), [IO.FileMode]::OpenOrCreate,
            [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $release = Get-SS3DRelease
        $tag = $release.tag_name
        $manifest = Join-Path $Root '.ss3d-release.json'
        $local = 'unknown (older download)'
        if (Test-Path -LiteralPath $manifest) {
            $local = (Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).tag
        }
        Write-Host "Installed: $local   Latest stable release: $tag"
        if ($local -match '^v[0-9]+\.[0-9]+\.[0-9]+$' -and
            [version]$local.Substring(1) -ge [version]$tag.Substring(1)) {
            Write-Host 'Already up to date (or newer).'
            return
        }
        if ($CheckOnly) { return }
        $assets = @($release.assets | Where-Object { $_.name -ceq "SS3D-Windows-$tag.zip" })
        if ($assets.Count -ne 1) { throw "Release $tag does not have exactly one Windows download. Try again later." }
        $asset = $assets[0]
        if ($asset.digest -notmatch '^sha256:[a-fA-F0-9]{64}$') {
            throw 'The release has no valid SHA-256 digest. Refusing to update.'
        }
        $expectedUrl = "https://github.com/$Repo/releases/download/$tag/SS3D-Windows-$tag.zip"
        if ($asset.browser_download_url -cne $expectedUrl) { throw 'Unexpected release download URL.' }
        # Keep staging names short: release files sit several folders deep under it (MAX_PATH).
        $stage = Join-Path $Root ('.ss3d-update-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
        New-Item -ItemType Directory -Path $stage | Out-Null
        $zip = Join-Path $stage 'release.zip'
        Write-Host "Downloading $tag... Your current installation stays in place until verification finishes."
        Invoke-WebRequest -Uri $expectedUrl -OutFile $zip -UseBasicParsing -TimeoutSec 600
        if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $asset.digest.Substring(7)) {
            throw 'Download SHA-256 mismatch. Your installation has not been changed.'
        }
        # This release becomes the next update's backup; check it fits there too (same name length as below).
        $nextBackup = Join-Path $Root '.ss3d-backups/00000000-000000-00000000'
        $newRoot = Expand-SS3DRelease $zip (Join-Path $stage 'x') $tag @($nextBackup)
        # Capture defaults BEFORE copying local maps over them. Also supports older releases without metadata.
        $defaults = @{}
        foreach ($folder in @('Game/Data/StationTemplates', 'Game/Data/Tilemaps')) {
            $path = Join-Path $newRoot $folder
            if (Test-Path -LiteralPath $path) {
                foreach ($file in Get-ChildItem -LiteralPath $path -File -Recurse) {
                    $relative = $file.FullName.Substring($newRoot.Length + 1).Replace('\', '/')
                    $defaults[$relative] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
                }
            }
        }
        @{ tag = $tag; defaults = $defaults } | ConvertTo-Json -Depth 4 |
            Set-Content -LiteralPath (Join-Path $newRoot '.ss3d-release.json') -Encoding UTF8
        $carried = @(Copy-SS3DLocalData $Root $newRoot)
        $moved = @($carried | Where-Object { $_.PSObject.Properties['Copy'] })
        $dropped = @($carried | Where-Object { $_.PSObject.Properties['Dropped'] })
        Assert-SS3DClosed
        $backup = Join-Path $Root ('.ss3d-backups/' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
        Install-SS3DRelease $Root $newRoot $backup
        $complete = $true
        Remove-SS3DOldStaging $Root
        $removed = Remove-SS3DOldBackups (Split-Path $backup -Parent) $backup
        Write-Host "Updated to $tag. Start Game\SS3D.exe as usual."
        foreach ($map in $moved) {
            Write-Host "$($map.Map) now has the $tag map. Your own version was kept as $($map.Copy)"
        }
        if ($dropped.Count) {
            Write-Host "Removed $($dropped.Count) unchanged copies of official maps; $OfficialMaps has the current ones."
        }
        Write-Host "Previous installation: $backup"
        if ($removed) { Write-Host "Removed $removed older backup(s); only the previous installation is kept." }
        Write-Host 'To roll back, close SS3D and run Game\SS3D.exe inside that backup folder.'
    } finally {
        # A backup left by a failed swap means restoring failed too: keep staging for manual recovery.
        $needsRecovery = -not $complete -and $backup -and (Test-Path -LiteralPath $backup)
        if ($stage -and (Test-Path -LiteralPath $stage) -and -not $needsRecovery) {
            Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
        }
        if ($lock) { $lock.Dispose() }
    }
}

# Dot-sourcing exposes functions to isolated tests without touching an installation.
if ($MyInvocation.InvocationName -ne '.') {
    $result = 0
    try {
        if ($WaitPid) { Wait-SS3DExit $WaitPid }
        Update-SS3D -Root $PSScriptRoot -CheckOnly:$CheckOnly
    }
    catch {
        Write-Host "Update failed: $($_.Exception.Message)" -ForegroundColor Red
        $result = 1
        # Launched from the game: keep the reason readable before the old version restarts.
        if ($Restart) { Read-Host 'Press Enter to restart SS3D' | Out-Null }
    }
    if ($Restart) { Start-SS3DGame $PSScriptRoot }
    exit $result
}
