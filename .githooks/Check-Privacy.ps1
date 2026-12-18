param(
    [Parameter(Mandatory)][ValidateSet('Commit', 'Message', 'Push')][string]$Action,
    [string]$MessageFile,
    [string]$RemoteName,
    [string]$PushUrl
)

# Keep settings in memory. Never pass a private value to Git or include it in errors.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# Windows PowerShell can prefix a piped object ID with a UTF-8 byte order mark.
[Console]::InputEncoding = [Text.UTF8Encoding]::new($false)
$OutputEncoding = [Text.Encoding]::ASCII
$reason = 'could not read the local preset settings'
$needles = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)

function Read-PrivateValues {
    $file = Join-Path $env:LOCALAPPDATA 'Intelligent Anime Library Organizer\presets.json'
    if (-not (Test-Path -LiteralPath $file)) { return } # Before the first save
    $settings = [IO.File]::ReadAllText($file) | ConvertFrom-Json
    if ($settings.Presets -isnot [array]) { throw 'Invalid presets' }
    foreach ($preset in $settings.Presets) {
        if ($preset.Name -isnot [string] -or [string]::IsNullOrWhiteSpace($preset.Name) -or
            $preset.Paths -isnot [array] -or
            $preset.Paths.Count -notin 3, 4) { throw 'Invalid preset' }
        # The public default label is part of the app's own data directory name.
        # Still protect its locations and reject saved settings under any name.
        if ($preset.Name -ne 'Anime Library') {
            [void]$needles.Add(($preset.Name -replace '[\\/]+', '/'))
        }
        foreach ($location in $preset.Paths) {
            if ($location -isnot [string]) { throw 'Invalid location' }
            if ($location.Trim()) {
                $path = $location.Trim() -replace '[\\/]+', '/'
                if ($path -notmatch '^[a-z]:/$') { $path = $path.TrimEnd('/') }
                if ($path) { [void]$needles.Add($path) }
            }
        }
    }
}

function Assert-PrivateDataAbsent([string]$Text, [bool]$CheckLiterals = $true) {
    if ($Text -cmatch '(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{40,}|-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY-----)' -or
        $Text -match 'https?://[^/\s:@]+:[^/\s@]+@') {
        $script:reason = 'a possible credential was found'
        throw 'Blocked'
    }
    # Also reject literal Windows locations and serialized presets on a new computer.
    if ($CheckLiterals -and ($Text -match '(?<![\w])[a-z]:[\\/]+[\w .-]' -or
        $Text -match '\\\\+[\w.-]+\\+[\w.$-]+' -or
        $Text -match '"Presets"\s*:\s*\[')) {
        $script:reason = 'a Windows folder location or serialized preset was found'
        throw 'Blocked'
    }
    $normalized = $Text -replace '[\\/]+', '/'
    foreach ($value in $needles) {
        if ($normalized.IndexOf($value, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $script:reason = 'a saved preset name or library location was found'
            throw 'Blocked'
        }
    }
}

function Assert-SafeObject([string]$Type, [byte[]]$Bytes) {
    $text = [Text.Encoding]::UTF8.GetString($Bytes)
    if ($Type -eq 'tree') {
        # Git stores each entry as mode, space, name, NUL, then a raw object ID.
        $privateFiles = 'presets\.json|appearance\.json|episode-durations-v1\.json|MoveHistory|' +
            'Intelligent Anime Library Organizer|JAM ShowTier\.exe|(?:Video|Intelligent Anime) Library Organizer\.exe|' +
            '\.env(?:\.(?!example\x00)[^\x00]+)?|\.git-credentials|\.ssh|hosts\.yml|' +
            '[^\x00]+\.(?:tmp|log|bak|local\.json|sqlite3?(?:-wal|-shm)?|db|pfx|p12|key|pem)'
        if ($text -match "[0-7]{5,6} ($privateFiles)\x00") {
            $script:reason = 'a private settings file, runtime file, credential or organizer executable was added'
            throw 'Blocked'
        }
    }
    # Vendor binaries can contain unrelated build paths. Always look for actual
    # private values in them, and reserve generic literal checks for text.
    Assert-PrivateDataAbsent $text ($text.IndexOf([char]0) -lt 0)
    # .NET embeds UTF-16 strings at either byte offset in compiled programs.
    if ($Type -eq 'blob' -and $Bytes.Length -gt 1) {
        foreach ($encoding in [Text.Encoding]::Unicode, [Text.Encoding]::BigEndianUnicode) {
            Assert-PrivateDataAbsent ($encoding.GetString($Bytes)) $false
            Assert-PrivateDataAbsent ($encoding.GetString($Bytes, 1, $Bytes.Length - 1)) $false
        }
    }
}

function Test-GitObjects([string[]]$Tips) {
    # Walk every reachable object once, including deleted files in older commits,
    # annotated tag messages, commit messages, directory entries and binary blobs.
    $ids = @($Tips | git --no-replace-objects rev-list --objects --no-object-names --stdin 2>$null)
    if ($LASTEXITCODE -ne 0 -or $ids.Count -eq 0) { throw 'Incomplete history' }
    $git = [Diagnostics.Process]::new()
    $git.StartInfo.FileName = 'git.exe'
    $git.StartInfo.Arguments = '--no-replace-objects cat-file --batch'
    $git.StartInfo.UseShellExecute = $false
    $git.StartInfo.RedirectStandardInput = $true
    $git.StartInfo.RedirectStandardOutput = $true
    $git.StartInfo.RedirectStandardError = $true
    $git.StartInfo.CreateNoWindow = $true
    try {
        [void]$git.Start()
        $git.BeginErrorReadLine()
        $stream = [IO.BufferedStream]::new($git.StandardOutput.BaseStream)
        foreach ($id in $ids) {
            $git.StandardInput.Write("$id" + [char]10)
            $git.StandardInput.Flush()
            $header = ''
            while (($next = $stream.ReadByte()) -ne 10) {
                if ($next -lt 0 -or $header.Length -gt 128) { throw 'Invalid header' }
                $header += [char]$next
            }
            if ($header -notmatch "^$id (blob|commit|tree|tag) (\d+)$") { throw 'Missing object' }
            $type = $Matches[1]
            $bytes = [byte[]]::new([int]$Matches[2])
            $offset = 0
            while ($offset -lt $bytes.Length) {
                $read = $stream.Read($bytes, $offset, $bytes.Length - $offset)
                if (-not $read) { throw 'Incomplete object' }
                $offset += $read
            }
            if ($stream.ReadByte() -ne 10) { throw 'Invalid object' }
            Assert-SafeObject $type $bytes
        }
        $git.StandardInput.Close()
        $git.WaitForExit()
        if ($git.ExitCode -ne 0) { throw 'Cannot read objects' }
    } finally {
        # On a blocked object, release the pipe so Git stops waiting for more IDs.
        try { $git.StandardInput.Close() } catch { }
        $git.Dispose()
    }
}

try {
    Read-PrivateValues
    $reason = 'Git could not verify the proposed changes'
    switch ($Action) {
        Commit {
            # Use the index, so an unstaged edit cannot hide staged private data.
            $tree = git write-tree 2>$null
            if ($LASTEXITCODE -ne 0) { throw 'Cannot read the index' }
            Test-GitObjects @($tree)
        }
        Message {
            Assert-PrivateDataAbsent ([IO.File]::ReadAllText((Resolve-Path -LiteralPath $MessageFile).ProviderPath))
        }
        Push {
            $reason = 'the GitHub destination could not be verified'
            . (Join-Path $PSScriptRoot 'PrivateOrigin.ps1')
            Assert-PrivateOrigin -RemoteName $RemoteName -PushUrl $PushUrl
            $reason = 'Git could not verify the proposed changes'
            $tips = @()
            while ($null -ne ($line = [Console]::ReadLine())) {
                if ($line -notmatch '^(\S+) ([0-9a-f]+) (\S+) [0-9a-f]+$') { throw 'Invalid ref' }
                if ($Matches[2] -match '^0+$') { continue } # Deleting a ref uploads no objects.
                $tips += $Matches[2]
                Assert-PrivateDataAbsent $Matches[3]
            }
            if ($tips.Count) {
                if ((git rev-parse --is-shallow-repository) -ne 'false' -or $LASTEXITCODE) { throw 'Incomplete clone' }
                Test-GitObjects $tips
            }
        }
    }
} catch {
    [Console]::Error.WriteLine("Privacy check blocked this operation because $reason. Review the changes and local settings. ($Action, line $($_.InvocationInfo.ScriptLineNumber))")
    exit 1
}
