# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

param(
    [Parameter(Mandatory)][ValidateSet('Commit', 'Message', 'Push', 'Source', 'Package')][string]$Action,
    [string]$MessageFile,
    [string]$RemoteName,
    [string]$PushUrl,
    [string]$SourceRoot,
    [string]$PackagePath
)

# Never pass private values to Git or echo the failing content or path.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
[Console]::InputEncoding = [Text.UTF8Encoding]::new($false)
$OutputEncoding = [Text.Encoding]::ASCII
$env:GIT_NO_LAZY_FETCH = '1'
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$reason = 'could not read local privacy settings, move history or duration cache'
$vendor = '8d999343dd13cbec73f3fcbc3062d4aac723c5d8'
# Approved Git blob IDs include earlier, visually reviewed screenshots for history.
$catalog = 'a3e56837eafca7adc385a0f15fba795693cfe481'
$screenshots = @{
    '8ffda409c7e09e3c74ead4bb40f32ee377cf9a7f' = 'docs/screenshots/organizer.png'
    'ab82d1f41b33e56372a97c84b102b23f44c52c4a' = 'docs/screenshots/color-themes.png'
    'bce9e1e64eeea2d0a7253b614f7ab3adb626a80b' = 'docs/screenshots/color-themes.png'
    '7e90ea6d05e86073ec2dcd9be0772e3e94a0adcf' = 'docs/screenshots/linux.png'
    'e352f4d40b1e58e04a4370fd2f0eabefa90d4163' = 'docs/screenshots/linux.png'
    '72e0bbf99fcaadd90d563d1b19fd61750d0c56e4' = 'docs/screenshots/color-themes.png'
    '2eca2b5dc9a3dbe2389b33197337f2d5b64ca174' = 'docs/screenshots/linux.png'
    '298ce84c5a0c037d20e9f0ba71dc97be1a5f8abe' = 'docs/screenshots/organizer.png'
    '9bf0603779eeb386b1bec0b500f0c28ee9506761' = 'docs/screenshots/color-themes.png'
    '071b83dbfe8cb2c870a292f0de00ef74f0bf9ac4' = 'docs/screenshots/organizer.png'
    '7adcf272a9db18c4325e2f9d8abd5eb19d0d5039' = 'docs/screenshots/organizer.png'
    'acde0221836ffe5ceda902309af48ed9602dfd52' = 'docs/screenshots/organizer.png'
    'e4fadf49b90b0bf397cbbeb4b6113c94e2e8f64c' = 'docs/screenshots/color-themes.png'
}

function Assert-PrivateDataAbsent([string]$Text, [bool]$MessageOrName = $false, [bool]$Binary = $false) {
    if ($rules.ContainsPrivate($Text, $MessageOrName, $Binary)) {
        $script:reason = 'a local preset, folder or move history value was found'
        throw 'Blocked'
    }
    $decoded = [ShowTierPrivacy]::Decode($Text)
    if ($decoded -cne $Text -and $rules.ContainsPrivate($decoded, $MessageOrName, $Binary)) {
        $script:reason = 'an escaped local value was found'
        throw 'Blocked'
    }
    if ($decoded -cmatch '(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{40,}|-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY-----)' -or
        $decoded -match 'https?://[^/\s:@]+:[^/\s@]+@') {
        $script:reason = 'a possible credential was found'
        throw 'Blocked'
    }
    if ($decoded -match '(?<![\w])[a-z]:[\\/]+[\w .-]' -or
        $decoded -match '\\\\+[\w.-]+\\+[\w.$-]+' -or
        $decoded -match '["\x27](?:Presets|Paths)["\x27]\s*:\s*\[' -or
        ($decoded -match '["\x27]Original["\x27]\s*:' -and $decoded -match '["\x27]Destination["\x27]\s*:') -or
        $decoded -match '["\x27](?:StartedUtc|Fingerprint|LastUsed)["\x27]\s*:' -or
        ($decoded -match '["\x27](?:Batch|Original|Destination)["\x27]\s*:' -and
         $decoded -match '["\x27](?:Id|Show|State|Note)["\x27]\s*:')) {
        $script:reason = 'a literal folder or serialized application data was found'
        throw 'Blocked'
    }
}

function Assert-SafePath([string]$Path, [string]$Id) {
    Assert-PrivateDataAbsent $Path $true
    $privateFiles = 'jam-video-library-sorter|presets\.json|appearance\.json|episode-durations-v1\.json|MoveHistory|' +
        'Intelligent Anime Library Organizer|\.env(?:\.(?!example$).+)?|\.git-credentials|\.ssh|hosts\.yml|' +
        '.+\.(?:tmp|log|bak|local\.json|sqlite3?(?:-wal|-shm)?|db|pfx|p12|key|pem|exe|pyc|zip|7z|rar|tar|tgz|tbz2?|txz|gz|bz2|xz|zst|cab|iso|jar)'
    if ($Path -match "(?:^|/)($privateFiles)$") {
        $script:reason = 'a local, runtime or archive file was added'
        throw 'Blocked'
    }
    if (($Id -eq $vendor -or $Path -match '\.dll$') -and
        ($Id -ne $vendor -or $Path -cnotin 'MediaInfo.dll','data/MediaInfo.dll','assets/MediaInfo.dll')) {
        $script:reason = 'an unreviewed library or library path was found'
        throw 'Blocked'
    }
    if (($Id -eq $catalog -or $Path -eq 'assets/JAM Themes.json') -and
        ($Id -ne $catalog -or $Path -cne 'assets/JAM Themes.json')) {
        $script:reason = 'an unreviewed palette collection or path was found'
        throw 'Blocked'
    }
    if (($screenshots.ContainsKey($Id) -or $Path -match '\.(?:png|jpe?g|webp|gif|bmp|ico|tiff?)$') -and
        $screenshots[$Id] -cne $Path) {
        $script:reason = 'an image or image path has not been reviewed'
        throw 'Blocked'
    }
}

function Assert-SafeBlob([byte[]]$Bytes, [string]$Id, [bool]$Executable = $false) {
    if (!$Executable -and $Id -ne $vendor -and !$screenshots.ContainsKey($Id)) {
        $script:reason = 'an unreviewed binary or invalid text file was found'
        $text = $utf8.GetString($Bytes)
        if ($text.IndexOf([char]0) -ge 0) { throw 'Blocked' }
        if ($Id -eq $catalog) {
            # Only this exact public Theme Builder asset (afa2c52) has reviewed
            # display text. Keep scanning its IDs, roles, colors and other fields.
            $text = $text -creplace '(?m)^      "(name|description)": "[^"\r\n]*",$',''
        }
        Assert-PrivateDataAbsent $text
        return
    }
    # Keep checking actual values in approved binaries and .NET wide strings.
    # Only the compiled app needs generic checks on embedded paths and records.
    foreach ($encoding in [Text.Encoding]::UTF8, [Text.Encoding]::Unicode, [Text.Encoding]::BigEndianUnicode) {
        $offsets = if ($encoding -eq [Text.Encoding]::UTF8) { 0 } else { 0, 1 }
        foreach ($offset in $offsets) {
            $text = $encoding.GetString($Bytes, $offset, $Bytes.Length - $offset)
            if ($Executable) { Assert-PrivateDataAbsent $text $false $true }
            elseif ($rules.ContainsPrivate($text, $false, $true)) {
                $script:reason = 'a local value was found in a binary'
                throw 'Blocked'
            }
        }
    }
}

function Assert-BuildFile([string]$Path, [byte[]]$Bytes) {
    if ($Bytes.Length -gt 32MB) { throw 'Oversized input' }
    if ($Path -ceq 'JAM ShowTier.exe') {
        Assert-SafeBlob $Bytes '' $true
        return
    }
    $sha = [Security.Cryptography.SHA1]::Create()
    try {
        $header = [Text.Encoding]::ASCII.GetBytes("blob $($Bytes.Length)" + [char]0)
        [void]$sha.TransformBlock($header, 0, $header.Length, $null, 0)
        [void]$sha.TransformFinalBlock($Bytes, 0, $Bytes.Length)
        $id = [BitConverter]::ToString($sha.Hash).Replace('-', '').ToLowerInvariant()
    } finally { $sha.Dispose() }
    Assert-SafePath $Path $id
    Assert-SafeBlob $Bytes $id
}

function Test-BuildInputs {
    $inputs = @('LICENSE', 'README.md', 'tools/Build.ps1', 'src/MainWindow.xaml', 'src/ThemeGallery.xaml',
        'src/ThemeManager.xaml', 'assets/JAM Themes.json', 'assets/MediaInfo.dll', 'assets/MediaInfo.License.html',
        'docs/screenshots/organizer.png', 'docs/screenshots/color-themes.png', 'docs/screenshots/linux.png')
    foreach ($item in Get-ChildItem -LiteralPath (Join-Path $SourceRoot 'src') -Filter '*.cs' -File -Force) {
        $inputs += 'src/' + $item.Name
    }
    foreach ($path in $inputs) {
        Assert-BuildFile $path ([IO.File]::ReadAllBytes((Join-Path $SourceRoot $path)))
    }
}

function Test-PackageContents {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    Assert-PrivateDataAbsent ([IO.Path]::GetFileName($PackagePath)) $true
    $archive = [IO.Compression.ZipFile]::OpenRead($PackagePath)
    try {
        foreach ($item in $archive.Entries) {
            if ($item.Length -gt 32MB) { throw 'Oversized entry' }
            Assert-PrivateDataAbsent $item.FullName $true
            $path = $item.FullName -creplace '^ShowTier/(app/)?', ''
            $stream = $item.Open()
            $reader = [IO.BinaryReader]::new($stream)
            try {
                $bytes = $reader.ReadBytes([int]$item.Length)
                if ($bytes.Length -ne $item.Length -or $stream.ReadByte() -ne -1) { throw 'Incomplete entry' }
                Assert-BuildFile $path $bytes
            } finally { $reader.Dispose() }
        }
    } finally { $archive.Dispose() }
    if ($MessageFile) { Test-Message }
}

function Test-Message {
    Assert-PrivateDataAbsent ([IO.File]::ReadAllText((Resolve-Path -LiteralPath $MessageFile).ProviderPath, $utf8)) $true
}

function Test-TreePaths([string]$Tree) {
    # NUL delimiting prevents quoted Git paths from hiding private names.
    $git = [Diagnostics.Process]::new()
    $git.StartInfo.FileName = 'git.exe'
    $git.StartInfo.Arguments = "--no-replace-objects ls-tree -rzt --full-tree $Tree"
    $git.StartInfo.UseShellExecute = $false
    $git.StartInfo.RedirectStandardOutput = $true
    $git.StartInfo.RedirectStandardError = $true
    $git.StartInfo.CreateNoWindow = $true
    try {
        [void]$git.Start()
        $git.BeginErrorReadLine()
        $reader = [IO.StreamReader]::new($git.StandardOutput.BaseStream, $utf8)
        $entries = $reader.ReadToEnd().Split([char]0)
        $git.WaitForExit()
        if ($git.ExitCode) { throw 'Unreadable tree' }
        foreach ($item in $entries) {
            if (!$item) { continue }
            if ($item -cnotmatch '^(?:040000|100644|100755) (?:tree|blob) ([0-9a-f]{40})\t([^\r\n]+)$') {
                throw 'Unexpected tree entry'
            }
            Assert-SafePath $Matches[2] $Matches[1]
        }
    } finally { $git.Dispose() }
}

function Test-GitObjects([string[]]$Tips) {
    # Walk every reachable object once, including deleted files in older commits,
    # annotated tag messages, commit messages, directory entries and binary blobs.
    $ids = @($Tips | git --no-replace-objects rev-list --objects --no-object-names --stdin 2>$null)
    if ($LASTEXITCODE -ne 0 -or $ids.Count -eq 0) { throw 'Incomplete history' }
    $trees = [Collections.Generic.HashSet[string]]::new()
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
            if ([long]$Matches[2] -gt 32MB) { throw 'Oversized object' }
            $bytes = [byte[]]::new([int]$Matches[2])
            $offset = 0
            while ($offset -lt $bytes.Length) {
                $read = $stream.Read($bytes, $offset, $bytes.Length - $offset)
                if (-not $read) { throw 'Incomplete object' }
                $offset += $read
            }
            if ($stream.ReadByte() -ne 10) { throw 'Invalid object' }
            switch ($type) {
                blob { Assert-SafeBlob $bytes $id }
                tree { if ($id -in $Tips) { [void]$trees.Add($id) } }
                commit {
                    $text = $utf8.GetString($bytes)
                    if ($text -cnotmatch '^tree ([0-9a-f]{40})\n') { throw 'Invalid commit' }
                    [void]$trees.Add($Matches[1])
                    Assert-PrivateDataAbsent $text $true
                }
                tag { Assert-PrivateDataAbsent ($utf8.GetString($bytes)) $true }
            }
        }
        $git.StandardInput.Close()
        $git.WaitForExit()
        if ($git.ExitCode -ne 0) { throw 'Cannot read objects' }
    } finally {
        # On a blocked object, release the pipe so Git stops waiting for more IDs.
        try { $git.StandardInput.Close() } catch { }
        $git.Dispose()
    }
    if (!$trees.Count) { throw 'Missing snapshot' }
    foreach ($tree in $trees) { Test-TreePaths $tree }
}

try {
    $source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ShowTierPrivacy.cs'))
    Add-Type -TypeDefinition $source -ReferencedAssemblies System.Runtime.Serialization,System.Xml
    # The exact reviewed Organizer.cs blob supplies ordinary public vocabulary.
    # No local working copy can grant itself exceptions. Missing means stricter checks.
    $vocabulary = ''
    if (Get-Command git -ErrorAction SilentlyContinue) {
        $ErrorActionPreference = 'Continue'
        $public = git -C (Split-Path -Parent $PSScriptRoot) --no-replace-objects cat-file blob c6a8b0ce3730aa3e0c17a48f347da0bd6ab92e50 2>$null
        if (!$LASTEXITCODE) { $vocabulary = $public -join "`n" }
        $ErrorActionPreference = 'Stop'
    }
    $rules = [ShowTierPrivacy]::new((Join-Path $env:LOCALAPPDATA 'Intelligent Anime Library Organizer'), $vocabulary)
    $reason = 'Git could not verify the proposed changes'
    switch ($Action) {
        Commit {
            # Use the index, so an unstaged edit cannot hide staged private data.
            $tree = git write-tree 2>$null
            if ($LASTEXITCODE -ne 0) { throw 'Cannot read the index' }
            Test-GitObjects @($tree)
        }
        Message { Test-Message }
        Source { Test-BuildInputs }
        Package { Test-PackageContents }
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
                Assert-PrivateDataAbsent $Matches[3] $true
            }
            if ($tips.Count) {
                if ((git rev-parse --is-shallow-repository) -ne 'false' -or $LASTEXITCODE) { throw 'Incomplete clone' }
                $grafts = git rev-parse --git-path info/grafts
                if ($LASTEXITCODE -or $env:GIT_GRAFT_FILE -or
                    ((Test-Path -LiteralPath $grafts) -and (Get-Item -LiteralPath $grafts).Length)) { throw 'Grafted history' }
                # Every pushed tip must resolve to a commit. Trees and blobs
                # alone have no trustworthy repository-relative file paths.
                $reason = 'a pushed reference does not point to a commit'
                foreach ($tip in $tips) {
                    git --no-replace-objects rev-parse --verify --quiet "$tip^{commit}" 2>$null | Out-Null
                    if ($LASTEXITCODE) { throw 'Invalid tip' }
                }
                $reason = 'Git could not verify the proposed changes'
                Test-GitObjects $tips
            }
        }
    }
} catch {
    [Console]::Error.WriteLine("Privacy check blocked this operation because $reason. Review the changes and local settings. ($Action, line $($_.InvocationInfo.ScriptLineNumber))")
    exit 1
}
