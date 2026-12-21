# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Used before fetching and again inside Git's pre-push hook. Never echo a URL
# or raw CLI error, since a misconfigured remote may contain credentials.
function Assert-PrivateOrigin {
    param([string]$RemoteName = 'origin', [string]$PushUrl)

    $repo = 'JramJAM/ShowTier'
    $allowed = '^(https://github\.com/|git@github\.com:|ssh://git@github\.com/)' +
        [regex]::Escape($repo) + '(\.git)?/?$'
    if ($RemoteName -cne 'origin' -or
        ($PSBoundParameters.ContainsKey('PushUrl') -and $PushUrl -cnotmatch $allowed)) {
        throw 'Unexpected push destination.'
    }
    $fetch = @(git remote get-url --all origin 2>$null)
    if ($LASTEXITCODE -ne 0 -or $fetch.Count -ne 1 -or $fetch[0] -cnotmatch $allowed) {
        throw 'Unexpected origin fetch URL.'
    }
    $push = @(git remote get-url --push --all origin 2>$null)
    if ($LASTEXITCODE -ne 0 -or $push.Count -ne 1 -or $push[0] -cnotmatch $allowed) {
        throw 'Unexpected origin push URL.'
    }
    $details = gh api --hostname github.com "repos/$repo" 2>$null
    if ($LASTEXITCODE -ne 0) { throw 'Could not verify the repository.' }
    $identity = $details | ConvertFrom-Json
    if ($identity.full_name -cne $repo -or $identity.id -ne 1502554296 -or
        $identity.visibility -cnotin 'private', 'public' -or
        ![object]::Equals($identity.private, ($identity.visibility -ceq 'private'))) {
        throw 'The repository identity or visibility is incorrect.'
    }
    if ($identity.default_branch -cne 'main') {
        throw 'Expected main as the GitHub default branch. Verify the repository before synchronizing.'
    }
}
