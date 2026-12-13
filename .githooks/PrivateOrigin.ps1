# Used before fetching and again inside Git's pre-push hook. Never echo a URL
# or raw CLI error, since a misconfigured remote may contain credentials.
function Assert-PrivateOrigin {
    param([string]$RemoteName = 'origin', [string]$PushUrl)

    $repo = 'JramJAM/JAM-Video-Library-Sorter'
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
    $details = gh repo view "github.com/$repo" --json nameWithOwner,visibility,defaultBranchRef 2>$null
    if ($LASTEXITCODE -ne 0) { throw 'Could not verify the private repository.' }
    $identity = $details | ConvertFrom-Json
    if ($identity.nameWithOwner -cne $repo -or $identity.visibility -cne 'PRIVATE') {
        throw 'The repository identity or visibility is incorrect.'
    }
    if ($identity.defaultBranchRef.name -cne 'main') {
        throw 'Expected main as the GitHub default branch. Verify the repository before synchronizing.'
    }
}
