# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Run Start before edits and Finish only after reviewing and validating the commits.
# Never stage files, create commits, stash work, merge divergent history or force-push.
param([Parameter(Mandatory)][ValidateSet('Start', 'Finish')][string]$Phase)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Invoke-SyncGit {
    # Suppress Git diagnostics that could contain local paths or credential URLs.
    $ErrorActionPreference = 'Continue'
    $output = @(& git -c core.quotepath=false @args 2>&1)
    if ($LASTEXITCODE -ne 0) {
        if ($output -match 'Privacy check blocked') {
            throw 'Privacy check blocked the upload. Review local settings and outgoing commits.'
        }
        throw "Git $($args[0]) failed. Local work has been preserved."
    }
    $output | Where-Object { $_ -is [string] }
}

function Confirm-SyncHooks {
    foreach ($hook in 'pre-commit', 'commit-msg', 'pre-push', 'Check-Privacy.ps1', 'ShowTierPrivacy.cs', 'PrivateOrigin.ps1') {
        if (-not (Test-Path -LiteralPath ".githooks/$hook" -PathType Leaf)) {
            throw 'Required privacy checks are missing.'
        }
    }
    $configured = git config --get core.hooksPath
    if ($LASTEXITCODE -eq 1) {
        $directory = Invoke-SyncGit rev-parse --git-path hooks
        if ((Test-Path -LiteralPath $directory) -and
            (Get-ChildItem -LiteralPath $directory -Force -File | Where-Object Name -NotLike '*.sample')) {
            throw 'Existing hooks need review before installing privacy checks.'
        }
        Invoke-SyncGit config --local core.hooksPath .githooks
    } elseif ($LASTEXITCODE -ne 0 -or $configured -cne '.githooks') {
        throw 'Unexpected hook configuration. Existing hooks have been preserved.'
    }
}

function Get-SyncState {
    Assert-PrivateOrigin
    Invoke-SyncGit fetch --quiet --no-tags --no-prune --no-recurse-submodules origin "refs/heads/${branch}:refs/remotes/origin/$branch"
    $counts = (Invoke-SyncGit rev-list --left-right --count 'HEAD...@{upstream}') -split '\s+'
    $local = Invoke-SyncGit rev-parse HEAD
    $remote = Invoke-SyncGit rev-parse '@{upstream}'
    if ([int]$counts[0] -and [int]$counts[1]) {
        throw "Histories diverged. Local $local and upstream $remote were preserved."
    }
    [pscustomobject]@{ Local = $local; Remote = $remote; Ahead = [int]$counts[0]; Behind = [int]$counts[1] }
}

function Update-SyncCheckout($State) {
    if (-not $State.Behind) { return }
    $incoming = @(Invoke-SyncGit diff --no-renames --name-only HEAD $State.Remote --)
    # No exclude rules here. Even an ignored local file must survive an update.
    $localFiles = @(Invoke-SyncGit ls-files --modified --deleted --others)
    $localFiles += @(Invoke-SyncGit diff --cached --no-renames --name-only)
    foreach ($path in $localFiles) {
        foreach ($newPath in $incoming) {
            if ($path -eq $newPath -or $path.StartsWith($newPath + '/', [StringComparison]::OrdinalIgnoreCase) -or
                $newPath.StartsWith($path + '/', [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Incoming changes overlap local files. Resolve the collision before synchronizing.'
            }
        }
    }
    Invoke-SyncGit merge --quiet --ff-only --no-autostash --no-overwrite-ignore $State.Remote | Out-Null
    Write-Output 'Fast-forwarded the checkout.'
}

if ($env:GIT_DIR -or $env:GIT_WORK_TREE -or $env:GIT_INDEX_FILE) { throw 'Run outside another Git operation.' }
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    if (Invoke-SyncGit rev-parse --show-prefix) { throw 'Expected the project root.' }
    $branch = Invoke-SyncGit symbolic-ref --short HEAD
    $upstream = Invoke-SyncGit for-each-ref '--format=%(upstream)' "refs/heads/$branch"
    if ($upstream -cne "refs/remotes/origin/$branch") {
        throw 'Use main tracking origin/main for shared development. Feature branches must track the matching branch on origin.'
    }
    . (Join-Path $PWD '.githooks/PrivateOrigin.ps1')
    $state = Get-SyncState
    Confirm-SyncHooks
    Update-SyncCheckout $state
    if ($state.Behind) { Confirm-SyncHooks }
    if ($state.Ahead -and $Phase -eq 'Finish') {
        if (Invoke-SyncGit status --porcelain -- .githooks) {
            throw 'Review changes to the privacy hooks before uploading.'
        }
        $addresses = Invoke-SyncGit log --format=%ae%n%ce '@{upstream}..HEAD'
        foreach ($address in $addresses) {
            if ($address -notmatch '^[^@\s]+@(?:users\.noreply\.github\.com|example\.invalid)$') {
                throw 'An outgoing commit may expose a personal email address. Review the commit identities.'
            }
        }
        Assert-PrivateOrigin
        # Pin the inspected tip. Additional branches, tags and working files stay local.
        try {
            Invoke-SyncGit push --quiet --no-follow-tags --recurse-submodules=no origin "$($state.Local):refs/heads/$branch"
        } catch {
            $failure = $_
            $latest = Get-SyncState
            Update-SyncCheckout $latest
            if ($latest.Ahead) { throw $failure }
        }
        $state = Get-SyncState
    }
    $head = Invoke-SyncGit rev-parse HEAD
    if ($state.Ahead -and $Phase -eq 'Start') {
        Write-Output "Local commits await review. Ahead $($state.Ahead), behind 0."
    } elseif ($head -cne $state.Remote -or (Invoke-SyncGit rev-list --left-right --count 'HEAD...@{upstream}') -notmatch '^0\s+0$') {
        throw 'Remote changed during synchronization. Fetch and review again.'
    } else {
        Write-Output "Synchronized $head. Ahead 0, behind 0."
    }
} finally {
    Pop-Location
}
