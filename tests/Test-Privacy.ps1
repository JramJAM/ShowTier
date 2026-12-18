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
$originalData = $env:LOCALAPPDATA
$originalProtocol = $env:GIT_ALLOW_PROTOCOL

function Invoke-TestGit([string[]]$Arguments, [string]$BlockReason) {
    # Windows PowerShell treats redirected Git stderr (including progress) as errors.
    $ErrorActionPreference = 'Continue'
    $lines = & git -C $repo @Arguments 2>&1
    $status = $LASTEXITCODE
    $output = $lines -join "`n"
    if ($BlockReason) {
        if ($output -match $name -or $output -match $folder) {
            throw "Hook revealed a private value while checking $BlockReason."
        }
        if ($status -eq 0 -or $output -notmatch 'Privacy check blocked' -or
            $output -match 'Git could not verify') {
            throw "Expected the privacy hook to block $BlockReason."
        }
    } elseif ($status -ne 0) {
        throw "Unexpected failure running git $($Arguments[0]) (exit $status)."
    }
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
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $settings))
    $data = @{ Selected = $name; Presets = @(
        @{ Name = 'Anime Library'; Paths = @($library, '', '') }
        @{ Name = $name; Paths = @('', '', '', '') }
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

    [IO.File]::WriteAllText((Join-Path $repo '.gitignore'), "presets.json`n")
    Invoke-TestGit @('add', '.gitignore')
    Invoke-TestGit @('commit', '-m', 'Initialize before first launch')
    $note = Join-Path $repo 'note.txt'
    [IO.File]::WriteAllText($note, 'Safe staged content with the public Anime Library label')
    Invoke-TestGit @('add', 'note.txt')
    [IO.File]::WriteAllText($settings, "{$name")
    Invoke-TestGit @('commit', '-m', 'Update notes') 'malformed settings'
    [IO.File]::WriteAllText($settings, ($data | ConvertTo-Json -Depth 5))
    [IO.File]::WriteAllText($note, $name)
    Invoke-TestGit @('commit', '-m', 'Clean baseline')
    Invoke-TestGit @('tag', '-a', 'safe', '-m', 'Safe checkpoint')
    Invoke-TestGit @('push', 'origin', 'main', 'refs/tags/safe')
    Invoke-TestGit @('tag', '-a', 'unsafe', '-m', "Checkpoint $name")
    Invoke-TestGit @('push', 'origin', 'refs/tags/unsafe') 'a private annotated tag message'

    Invoke-TestGit @('add', 'note.txt')
    [IO.File]::WriteAllText($note, 'Safe working copy')
    Invoke-TestGit @('commit', '-m', 'Update notes') 'a staged preset name hidden by an unstaged edit'
    [IO.File]::WriteAllText($note, $library.Replace('\', '\\'))
    Invoke-TestGit @('add', 'note.txt')
    Invoke-TestGit @('commit', '-m', 'Update notes') 'an escaped folder location'
    [IO.File]::WriteAllText($note, 'Safe update')
    Invoke-TestGit @('add', 'note.txt')
    Invoke-TestGit @('commit', '-m', "Update $name") 'a preset name in a commit message'

    [IO.File]::WriteAllText((Join-Path $repo 'presets.json'), '{}')
    Invoke-TestGit @('add', '-f', 'presets.json')
    Invoke-TestGit @('commit', '-m', 'Add settings') 'a forced settings file'
    Invoke-TestGit @('rm', '--cached', 'presets.json')

    foreach ($privateFile in 'cache.sqlite3', 'settings.local.json', '.env', 'backup.key',
        'JAM ShowTier.exe', 'Video Library Organizer.exe', 'Intelligent Anime Library Organizer.exe') {
        [IO.File]::WriteAllText((Join-Path $repo $privateFile), 'Synthetic fixture')
        Invoke-TestGit @('add', '-f', $privateFile)
        Invoke-TestGit @('commit', '-m', 'Add data') 'a forced local file'
        Invoke-TestGit @('rm', '--cached', $privateFile)
    }
    [IO.File]::WriteAllText($note, ('gh' + 'p_' + ('a' * 36)))
    Invoke-TestGit @('add', 'note.txt')
    Invoke-TestGit @('commit', '-m', 'Update notes') 'a synthetic token'
    [IO.File]::WriteAllText($note, 'Safe update')
    Invoke-TestGit @('add', 'note.txt')

    # Simulate a bypassed commit followed by a clean tip. Push must check both.
    [IO.File]::WriteAllBytes((Join-Path $repo 'build.bin'), [Text.Encoding]::Unicode.GetBytes($library))
    Invoke-TestGit @('add', 'build.bin')
    Invoke-TestGit @('commit', '-m', 'Add build') 'a UTF-16 folder location'
    Invoke-TestGit @('commit', '--no-verify', '-m', 'Add build')
    Invoke-TestGit @('rm', 'build.bin')
    Invoke-TestGit @('commit', '-m', 'Remove build')
    Invoke-TestGit @('push', 'origin', 'main') 'a private value in an intermediate commit'
    Write-Output 'Passed staged content, messages, missing and malformed settings, binary data, branch and tag pushes, and history checks.'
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
