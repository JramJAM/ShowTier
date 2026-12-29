# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Run with Windows PowerShell and Git for Windows. Both repositories are disposable.
$ErrorActionPreference = 'Stop'
if ($env:GIT_DIR -or $env:GIT_WORK_TREE -or $env:GIT_INDEX_FILE) {
    throw 'Run the privacy tests outside another Git operation.'
}
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$fixture = Join-Path $temp ('organizer-privacy-' + [Guid]::NewGuid().ToString('N'))
$repo = Join-Path $fixture 'Local copy'
$remote = Join-Path $fixture 'Remote.git'
$project = Split-Path -Parent $PSScriptRoot
$name = 'TestPreset-' + [Guid]::NewGuid().ToString('N')
$folder = 'TestLibrary-' + [Guid]::NewGuid().ToString('N')
$library = 'X:' + '\' + $folder
# A generic drive-letter check cannot catch copies of these relative locations.
$suffix = [Guid]::NewGuid().ToString('N')
$stage = "Preset-$suffix\Pending"
$sourceRoot = "Source-$suffix\Incoming"
$targetRoot = "Target-$suffix\Sorted"
$cacheRoot = "Cache-$suffix\Unsorted"
$show = "Synthetic Series $suffix"
$record = @{
    Id = [Guid]::NewGuid().ToString('N')
    Batch = [Guid]::NewGuid().ToString('N')
    StartedUtc = '/Date(1720123456789)/'
    Show = $show
    Original = "$sourceRoot\$show"
    Destination = "$targetRoot\$show"
    State = 4
    Fingerprint = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes($suffix))
    Note = "Synthetic issue $suffix"
}
$cacheEntry = @{
    Path = "$cacheRoot\Other Series\sample.mkv"
    Length = 256; Written = 123456789; Created = 123456700; Milliseconds = 1500; LastUsed = 123456799
}
$originalData = $env:LOCALAPPDATA
$originalProtocol = $env:GIT_ALLOW_PROTOCOL

function Invoke-TestGit([string[]]$Arguments, [string]$BlockReason) {
    # Windows PowerShell treats redirected Git stderr (including progress) as errors.
    $ErrorActionPreference = 'Continue'
    $lines = & git -C $repo @Arguments 2>&1
    $status = $LASTEXITCODE
    $output = $lines -join "`n"
    if ($BlockReason) {
        if ($status -eq 0 -or $output -notmatch 'Privacy check blocked' -or
            $output -match 'Git could not verify') {
            throw "Expected the privacy hook to block $BlockReason."
        }
        foreach ($value in $name, $folder, $suffix, $record.Id, $record.Batch, $record.Fingerprint, '1720123456789') {
            if ($output.IndexOf($value, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                throw "Hook revealed a private value while checking $BlockReason."
            }
        }
    } elseif ($status -ne 0) {
        throw "Unexpected failure running git $($Arguments[0]) (exit $status)."
    }
}

function Test-StagedText([string]$Text, [string]$Reason) {
    [IO.File]::WriteAllText($note, $Text)
    Invoke-TestGit @('add', 'note.txt')
    Invoke-TestGit @('commit', '-m', 'Update notes') $Reason
}

function Test-OriginGuard {
    # Stub only the two CLI queries. No credentials or network are needed.
    . (Join-Path $project '.githooks\PrivateOrigin.ps1')
    $owner = 'JramJAM/ShowTier'
    $url = "https://github.com/$owner.git"
    $other = 'https://example.invalid/other.git'
    $LASTEXITCODE = 0
    function git { if ('--push' -in $args) { $push } else { $fetch } }
    function gh { @{ full_name = $identity; id = $number; visibility = $visibility; private = $isPrivate; default_branch = $defaultBranch } | ConvertTo-Json }

    foreach ($case in 'valid', 'extra push URL', 'wrong fetch', 'wrong destination', 'wrong remote',
        'wrong owner', 'wrong ID', 'inconsistent', 'public', 'unavailable', 'wrong default branch') {
        $fetch = $push = $target = $url
        $remoteName = 'origin'
        $identity = $owner
        $visibility = 'private'
        $number = 1502554296
        $isPrivate = $true
        $defaultBranch = 'main'
        switch ($case) {
            'extra push URL' { $push = @($url, $other) }
            'wrong fetch' { $fetch = $other }
            'wrong destination' { $target = $other }
            'wrong remote' { $remoteName = 'other' }
            'wrong owner' { $identity = 'another/repository' }
            'public' { $visibility = 'public'; $isPrivate = $false }
            'wrong ID' { $number = 1 }
            'inconsistent' { $isPrivate = $false }
            'unavailable' { $visibility = $null }
            'wrong default branch' { $defaultBranch = 'other' }
        }
        $blocked = $false
        try { Assert-PrivateOrigin -RemoteName $remoteName -PushUrl $target }
        catch { $blocked = $true }
        if ($blocked -ne ($case -notin 'valid', 'public')) { throw "Unexpected destination check result for $case." }
    }
    Write-Output 'Passed public and private repository, destination, visibility and failure checks.'
}

try {
    Test-OriginGuard
    $env:LOCALAPPDATA = Join-Path $fixture 'Local data'
    $env:GIT_ALLOW_PROTOCOL = 'file'
    $settings = Join-Path $env:LOCALAPPDATA 'Intelligent Anime Library Organizer\presets.json'
    $profileDir = Split-Path -Parent $settings
    $historyDir = Join-Path $profileDir 'MoveHistory'
    [void][IO.Directory]::CreateDirectory($historyDir)
    $historyFile = Join-Path $historyDir ($record.Id + '.json')
    $cacheFile = Join-Path $profileDir 'episode-durations-v1.json'
    $data = @{ Selected = $name; Presets = @(
        @{ Name = 'Anime Library'; Paths = @($library, '', '') }
        @{ Name = $name; Paths = @('', '', '', $stage) }
    ) }

    [void][IO.Directory]::CreateDirectory($repo)
    Invoke-TestGit @('init', '--initial-branch=main')
    Invoke-TestGit @('init', '--bare', '--initial-branch=main', $remote)
    Invoke-TestGit @('config', 'user.name', 'Test')
    Invoke-TestGit @('config', 'user.email', 'test@example.invalid')
    Invoke-TestGit @('config', 'commit.gpgSign', 'false')
    Invoke-TestGit @('config', 'tag.gpgSign', 'false')
    Invoke-TestGit @('remote', 'add', 'origin', $remote)
    Copy-Item -LiteralPath (Join-Path $project '.githooks') -Destination $repo -Recurse
    # This disposable repository permits only local file transport.
    $guard = 'function Assert-PrivateOrigin { if ($env:GIT_ALLOW_PROTOCOL -ne "file") { throw "Unexpected protocol" } }'
    [IO.File]::WriteAllText((Join-Path $repo '.githooks\PrivateOrigin.ps1'), $guard)
    Invoke-TestGit @('config', '--local', 'core.hooksPath', '.githooks')

    Copy-Item -LiteralPath (Join-Path $project '.gitignore') -Destination $repo
    Invoke-TestGit @('add', '.gitignore')
    Invoke-TestGit @('commit', '-m', 'Initialize before first launch')
    $note = Join-Path $repo 'note.txt'
    $recordJson = ConvertTo-Json -InputObject $record -Compress
    $cacheJson = ConvertTo-Json -InputObject @($cacheEntry) -Compress
    $default = @{ Name = 'Anime Library'; Paths = @('', '', '') }
    Test-StagedText (@{ Presets = @($default) } | ConvertTo-Json -Depth 5) 'renamed presets without a profile'
    Test-StagedText ($default | ConvertTo-Json) 'a single serialized preset without a profile'
    # Forward slashes prevent the generic UNC rule from matching escaped JSON.
    Test-StagedText $recordJson.Replace('\\', '/') 'a renamed move record without a profile'
    Test-StagedText $cacheJson.Replace('\\', '/') 'a renamed duration cache without a profile'

    # Simulate commits made before local history exists. No hook needs disabling.
    # Each branch has a clean tip, with only one copied field in its parent.
    foreach ($branch in 'earlier-content', 'earlier-message') {
        Invoke-TestGit @('switch', '-c', $branch, 'main')
        $inFile = $branch -eq 'earlier-content'
        $text = if ($inFile) { $show } else { 'Synthetic text' }
        $message = if ($inFile) { 'Add text' } else { "Earlier note $($record.Batch)" }
        [IO.File]::WriteAllText($note, $text)
        Invoke-TestGit @('add', 'note.txt')
        Invoke-TestGit @('commit', '-m', $message)
        Invoke-TestGit @('rm', 'note.txt')
        Invoke-TestGit @('commit', '-m', 'Remove text')
    }
    Invoke-TestGit @('switch', 'main')
    [IO.File]::WriteAllText($note, 'Safe staged content with the public Anime Library label')
    Invoke-TestGit @('add', 'note.txt')
    [IO.File]::WriteAllText($historyFile, "{$suffix")
    Invoke-TestGit @('commit', '-m', 'Update notes') 'malformed move history'
    [IO.File]::WriteAllText($historyFile, $recordJson)
    [IO.File]::WriteAllText($cacheFile, "[$suffix")
    Invoke-TestGit @('commit', '-m', 'Update notes') 'a malformed duration cache'
    [IO.File]::WriteAllText($cacheFile, $cacheJson)
    # No presets file exists on this machine yet.
    Invoke-TestGit @('push', 'origin', 'main')
    Invoke-TestGit @('push', 'origin', 'earlier-content') 'a deleted show name in history'
    Invoke-TestGit @('push', 'origin', 'earlier-message') 'an earlier commit message containing a batch ID'
    [IO.File]::WriteAllText($settings, "{$name")
    Invoke-TestGit @('commit', '-m', 'Update notes') 'malformed settings'
    [IO.File]::WriteAllText($settings, ($data | ConvertTo-Json -Depth 5))
    [IO.File]::WriteAllText($note, $name)
    Invoke-TestGit @('commit', '-m', 'Clean baseline')
    Invoke-TestGit @('tag', '-a', 'safe', '-m', 'Safe checkpoint')
    Invoke-TestGit @('push', 'origin', 'main', 'refs/tags/safe')
    Invoke-TestGit @('tag', '-a', 'tree-tag', '-m', 'Tree snapshot', 'HEAD^{tree}')
    Invoke-TestGit @('push', 'origin', 'refs/tags/tree-tag') 'a tag targeting an unrooted tree'
    Invoke-TestGit @('tag', '-a', 'unsafe', '-m', "Checkpoint $name")
    Invoke-TestGit @('push', 'origin', 'refs/tags/unsafe') 'a private annotated tag message'

    Invoke-TestGit @('add', 'note.txt')
    [IO.File]::WriteAllText($note, 'Safe working copy')
    Invoke-TestGit @('commit', '-m', 'Update notes') 'a staged preset name hidden by an unstaged edit'
    Test-StagedText $library.Replace('\', '\\') 'an escaped folder location'
    Test-StagedText $name.Replace('T', '\u0054') 'a JSON-escaped preset label'
    Test-StagedText $stage.Replace('\', '/').ToUpperInvariant() 'the fourth preset path'
    Test-StagedText $sourceRoot.Replace('\', '\\') 'a history-only staging root'
    Test-StagedText $targetRoot.Replace('\', '/') 'a history-only destination root'
    Test-StagedText $cacheRoot 'a cache-only staging root'
    $instant = [DateTimeOffset]::FromUnixTimeMilliseconds(1720123456789)
    Test-StagedText ($instant.LocalDateTime.ToString('g')) 'a copied Move History display time'
    foreach ($field in 'Id', 'Batch', 'Show', 'StartedUtc', 'Note', 'Fingerprint') {
        Test-StagedText $record[$field] "a copied $field field"
    }
    [IO.File]::WriteAllText($note, 'Safe update')
    Invoke-TestGit @('add', 'note.txt')
    Invoke-TestGit @('commit', '-m', "Update $name") 'a preset name in a commit message'
    foreach ($value in $stage, $sourceRoot, $cacheRoot, $record.Id, $show, $record.Note, $record.StartedUtc, $record.Fingerprint) {
        Invoke-TestGit @('commit', '-m', "Update $value") 'a copied location or move field in a commit message'
    }

    [IO.File]::WriteAllText((Join-Path $repo 'presets.json'), '{}')
    Invoke-TestGit @('add', '-f', 'presets.json')
    Invoke-TestGit @('commit', '-m', 'Add settings') 'a forced settings file'
    Invoke-TestGit @('rm', '--cached', 'presets.json')

    [void][IO.Directory]::CreateDirectory((Join-Path $repo 'MoveHistory'))
    foreach ($privateFile in 'cache.sqlite3', 'settings.local.json', '.env', 'backup.key',
        'appearance.json', 'episode-durations-v1.json', 'MoveHistory/sample.json', ($record.Id + '.txt'),
        'JAM ShowTier.exe', 'Video Library Organizer.exe', 'Intelligent Anime Library Organizer.exe') {
        [IO.File]::WriteAllText((Join-Path $repo $privateFile), 'Synthetic fixture')
        Invoke-TestGit @('add', '-f', $privateFile)
        Invoke-TestGit @('commit', '-m', 'Add data') 'a forced local file'
        Invoke-TestGit @('rm', '--cached', $privateFile)
    }
    $catalog = 'assets/JAM Themes.json'
    [void][IO.Directory]::CreateDirectory((Join-Path $repo 'assets'))
    $public = [IO.File]::ReadAllBytes((Join-Path $project $catalog))
    [IO.File]::WriteAllBytes((Join-Path $repo $catalog), ($public + [byte]32))
    Invoke-TestGit @('add', $catalog)
    Invoke-TestGit @('commit', '-m', 'Change collection') 'modified bundled themes'
    [IO.File]::WriteAllBytes((Join-Path $repo $catalog), $public)
    Invoke-TestGit @('add', $catalog)
    Invoke-TestGit @('commit', '-m', 'Bundle reviewed themes')
    [IO.File]::WriteAllBytes((Join-Path $repo 'copy.json'), $public)
    Invoke-TestGit @('add', 'copy.json')
    Invoke-TestGit @('commit', '-m', 'Duplicate asset') 'unexpected collection path'
    Invoke-TestGit @('rm', '--cached', 'copy.json')
    $screens = 'docs/screenshots'
    [void][IO.Directory]::CreateDirectory((Join-Path $repo $screens))
    $png = "$screens/organizer.png"
    $image = [IO.File]::ReadAllBytes((Join-Path $project $png))
    [IO.File]::WriteAllBytes((Join-Path $repo $png), ($image + [byte]0))
    Invoke-TestGit @('add', '-f', $png)
    Invoke-TestGit @('commit', '-m', 'Change screenshot') 'a modified screenshot at an approved path'
    [IO.File]::WriteAllBytes((Join-Path $repo $png), $image)
    Invoke-TestGit @('add', '-f', $png)
    Invoke-TestGit @('commit', '-m', 'Include a reviewed screenshot')
    $zip = [byte[]]::new(22)
    $zip[0], $zip[1], $zip[2], $zip[3] = 80, 75, 5, 6
    [IO.File]::WriteAllBytes((Join-Path $repo 'copy.zip'), $zip)
    Invoke-TestGit @('add', '-f', 'copy.zip')
    Invoke-TestGit @('commit', '-m', 'Include archive') 'an unreviewed ZIP'
    Invoke-TestGit @('rm', '--cached', 'copy.zip')
    [IO.File]::WriteAllText($note, ('gh' + 'p_' + ('a' * 36)))
    Invoke-TestGit @('add', 'note.txt')
    Invoke-TestGit @('commit', '-m', 'Update notes') 'a synthetic token'
    [IO.File]::WriteAllText($note, 'Safe update')
    Invoke-TestGit @('add', 'note.txt')

    [IO.File]::WriteAllBytes((Join-Path $repo 'build.bin'), [Text.Encoding]::Unicode.GetBytes($library))
    Invoke-TestGit @('add', '-f', 'build.bin')
    Invoke-TestGit @('commit', '-m', 'Add build') 'a UTF-16 folder location'
    Invoke-TestGit @('rm', '--cached', 'build.bin')
    [IO.File]::WriteAllText($note, 'Move History and Staging are available in ShowTier.')
    Invoke-TestGit @('add', 'note.txt')
    Invoke-TestGit @('commit', '-m', 'Document Move History and Staging')
    Invoke-TestGit @('push', 'origin', 'main')
    Write-Output 'Passed preset, staging, Move History, cache, message, binary, screenshot, tag and outgoing history checks.'
} finally {
    $env:LOCALAPPDATA = $originalData
    $env:GIT_ALLOW_PROTOCOL = $originalProtocol
    if (Test-Path -LiteralPath $fixture) {
        $resolved = (Resolve-Path -LiteralPath $fixture).ProviderPath
        if ([IO.Path]::GetDirectoryName($resolved) -ne $temp -or
            [IO.Path]::GetFileName($resolved) -notmatch '^organizer-privacy-[a-f0-9]{32}$') {
            throw 'Unexpected privacy test directory. Cleanup stopped.'
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
        if (Test-Path -LiteralPath $resolved) { throw 'Privacy test cleanup failed.' }
    }
}
