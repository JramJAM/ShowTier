# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Test two Windows checkouts against a disposable local Git repository.
$ErrorActionPreference = 'Stop'
if ($env:GIT_DIR -or $env:GIT_WORK_TREE -or $env:GIT_INDEX_FILE) {
    throw 'Run the sync tests outside another Git operation.'
}
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$fixture = Join-Path $temp ('organizer-sync-' + [Guid]::NewGuid().ToString('N'))
$first = Join-Path $fixture 'First copy'
$second = Join-Path $fixture 'Second copy'
$remote = Join-Path $fixture 'Remote.git'
$project = Split-Path -Parent $PSScriptRoot
$privateValue = 'Synthetic-' + [Guid]::NewGuid().ToString('N')
$originalData = $env:LOCALAPPDATA
$originalProtocol = $env:GIT_ALLOW_PROTOCOL
$originalConfig = $env:GIT_CONFIG_GLOBAL

function Invoke-FixtureGit([string]$Repo, [string[]]$Arguments) {
    $ErrorActionPreference = 'Continue'
    $lines = @(& git -C $Repo @Arguments 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Fixture Git operation failed ($($Arguments[0]))." }
    if ($Arguments[0] -eq 'rev-parse' -or ($Arguments[0] -eq 'config' -and $Arguments[1] -eq '--get')) {
        return [string]$lines[-1]
    }
}

function Invoke-FixtureSync([string]$Repo, [string]$Phase, [switch]$Blocked) {
    Push-Location -LiteralPath $Repo
    try {
        $ErrorActionPreference = 'Continue'
        $lines = & powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\Sync-Project.ps1 -Phase $Phase 2>&1
        $failed = $LASTEXITCODE -ne 0
        if (($lines -join "`n").Contains($privateValue)) { throw 'Sync exposed a private value.' }
        if ($failed -ne $Blocked.IsPresent) { throw "Unexpected $Phase result at test line $($MyInvocation.ScriptLineNumber)." }
    } finally { Pop-Location }
}

function Assert-FixtureHead([string]$Repo, [string]$Expected) {
    if ($Expected -notmatch '^[0-9a-f]{40}$' -or (Invoke-FixtureGit $Repo @('rev-parse', 'HEAD')) -ne $Expected) {
        throw "Unexpected revision at test line $($MyInvocation.ScriptLineNumber)."
    }
}

function Add-FixtureChange([string]$Repo, [string]$File, [string]$Content) {
    [IO.File]::WriteAllText((Join-Path $Repo $File), $Content)
    Invoke-FixtureGit $Repo @('add', '-f', '--', $File)
    Invoke-FixtureGit $Repo @('commit', '-m', 'Update fixture')
    return Invoke-FixtureGit $Repo @('rev-parse', 'HEAD')
}

try {
    [void][IO.Directory]::CreateDirectory($fixture)
    $env:GIT_ALLOW_PROTOCOL = 'file'
    $env:GIT_CONFIG_GLOBAL = Join-Path $fixture 'gitconfig'
    $env:LOCALAPPDATA = Join-Path $fixture 'Local data'
    $settings = Join-Path $env:LOCALAPPDATA 'Intelligent Anime Library Organizer\presets.json'
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $settings))
    Invoke-FixtureGit $fixture @('init', '--bare', '--initial-branch=main', $remote)
    foreach ($copy in $first, $second) {
        Invoke-FixtureGit $fixture @('clone', '--quiet', $remote, $copy)
        Invoke-FixtureGit $copy @('config', 'user.name', 'Test')
        Invoke-FixtureGit $copy @('config', 'user.email', 'test@example.invalid')
        if ($copy -eq $second) {
            Invoke-FixtureSync $copy Start
            if ((Invoke-FixtureGit $copy @('config', '--get', 'core.hooksPath')) -ne '.githooks') {
                throw 'Privacy hooks were not enabled on the fresh clone.'
            }
            continue
        }
        Invoke-FixtureGit $copy @('config', 'core.hooksPath', '.githooks')

        # Only the disposable copy substitutes the GitHub identity check.
        Copy-Item -LiteralPath (Join-Path $project '.githooks') -Destination $copy -Recurse
        $guard = 'function Assert-PrivateOrigin { if ($env:GIT_ALLOW_PROTOCOL -ne "file") { throw "Unexpected protocol" } }'
        [IO.File]::WriteAllText((Join-Path $copy '.githooks\PrivateOrigin.ps1'), $guard)
        [void][IO.Directory]::CreateDirectory((Join-Path $copy 'tools'))
        Copy-Item -LiteralPath (Join-Path $project 'tools\Sync-Project.ps1') -Destination (Join-Path $copy 'tools')
        [IO.File]::WriteAllText((Join-Path $copy '.gitignore'), "incoming.txt`n")
        Invoke-FixtureGit $copy @('add', '.githooks', 'tools', '.gitignore')
        Invoke-FixtureGit $copy @('commit', '-m', 'Initialize fixture')
        Invoke-FixtureGit $copy @('push', '-u', 'origin', 'main')
    }

    $base = Invoke-FixtureGit $remote @('rev-parse', 'HEAD')
    Invoke-FixtureGit $first @('branch', '--unset-upstream')
    Invoke-FixtureSync $first Start -Blocked
    Invoke-FixtureGit $first @('branch', '--set-upstream-to=origin/main')
    Invoke-FixtureGit $first @('branch', '-m', 'feature')
    Invoke-FixtureSync $first Finish -Blocked
    Invoke-FixtureGit $first @('branch', '-m', 'main')
    Assert-FixtureHead $remote $base
    $candidate = Add-FixtureChange $first 'note.txt' $privateValue
    Invoke-FixtureSync $first Start
    Assert-FixtureHead $remote $base
    Assert-FixtureHead $first $candidate

    # A preset saved after the commit must still block the upload.
    $data = @{ Selected = $privateValue; Presets = @(@{ Name = $privateValue; Paths = @('', '', '') }) }
    [IO.File]::WriteAllText($settings, ($data | ConvertTo-Json -Depth 4))
    Invoke-FixtureSync $first Finish -Blocked
    Assert-FixtureHead $remote $base
    Assert-FixtureHead $first $candidate
    Remove-Item -LiteralPath $settings
    Invoke-FixtureSync $first Finish
    Invoke-FixtureSync $second Start
    Assert-FixtureHead $remote $candidate
    Assert-FixtureHead $second $candidate

    Invoke-FixtureGit $second @('config', 'user.email', 'synthetic@example.org')
    $personal = Add-FixtureChange $second 'note.txt' 'Review the commit address'
    Invoke-FixtureSync $second Finish -Blocked
    Assert-FixtureHead $remote $candidate
    Assert-FixtureHead $second $personal
    Invoke-FixtureGit $second @('config', 'user.email', 'test@example.invalid')
    # Only the unpushed synthetic fixture is corrected here.
    Invoke-FixtureGit $second @('commit', '--amend', '--no-edit', '--reset-author')

    $local = Join-Path $first 'incoming.txt'
    [IO.File]::WriteAllText($local, 'Local only')
    $incoming = Add-FixtureChange $second 'incoming.txt' 'Incoming'
    Invoke-FixtureSync $second Finish
    Invoke-FixtureSync $first Start -Blocked
    Assert-FixtureHead $first $candidate
    if ([IO.File]::ReadAllText($local) -ne 'Local only') { throw 'Ignored file was overwritten.' }
    Remove-Item -LiteralPath $local
    Invoke-FixtureSync $first Start
    Assert-FixtureHead $first $incoming

    $left = Add-FixtureChange $first 'note.txt' 'First change'
    $right = Add-FixtureChange $second 'note.txt' 'Second change'
    Invoke-FixtureSync $second Finish
    Invoke-FixtureSync $first Start -Blocked
    Invoke-FixtureSync $first Finish -Blocked
    Assert-FixtureHead $first $left
    Assert-FixtureHead $remote $right
    Write-Output 'Passed hook setup, two-way sync, local-only start, preset and email rejection, ignored collision and divergence.'
} finally {
    $env:LOCALAPPDATA = $originalData
    $env:GIT_ALLOW_PROTOCOL = $originalProtocol
    $env:GIT_CONFIG_GLOBAL = $originalConfig
    if (Test-Path -LiteralPath $fixture) {
        $resolved = (Resolve-Path -LiteralPath $fixture).ProviderPath
        if ([IO.Path]::GetDirectoryName($resolved) -ne $temp -or
            [IO.Path]::GetFileName($resolved) -notmatch '^organizer-sync-[a-f0-9]{32}$') {
            throw 'Unexpected sync test directory. Cleanup stopped.'
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
        if (Test-Path -LiteralPath $resolved) { throw 'Sync test cleanup failed.' }
    }
}
