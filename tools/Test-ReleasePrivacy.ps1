# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Recheck the exact Windows archive and, optionally, the notes intended for GitHub.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$PackagePath,
    [ValidateNotNullOrEmpty()][string]$MessageFile
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$scanner = Join-Path $root '.githooks\Check-Privacy.ps1'
$archive = $null
try {
    $zip = (Get-Item -LiteralPath $PackagePath -Force).FullName
    $options = @('-Action', 'Package', '-PackagePath', $zip)
    if ($PSBoundParameters.ContainsKey('MessageFile')) {
        $notes = Get-Item -LiteralPath $MessageFile -Force
        if ($notes.PSIsContainer) { throw 'Missing notes file.' }
        $body = [IO.File]::ReadAllText($notes.FullName)
        if ([IO.Path]::GetFileName($zip) -cnotmatch '^JAM ShowTier-Windows-([0-9]{8})\.zip$') { throw 'Unknown release tag.' }
        $source = "https://github.com/JramJAM/ShowTier/archive/refs/tags/$($Matches[1]).zip"
        $library = 'https://mediaarea.net/download/source/libmediainfo/26.10/libmediainfo_26.10_AllInclusive.7z'
        if (!$body.Contains($source) -or !$body.Contains($library)) { throw 'Missing corresponding source links.' }
        $options += @('-MessageFile', $notes.FullName)
    }

    # Keep the archive open read-only through both checks. Remove each expected
    # path exactly once so duplicates, case changes and extra entries fail.
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    $expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    $expected.Add('ShowTier/JAM ShowTier.exe', '')
    $expected.Add('ShowTier/app/LICENSE', 'LICENSE')
    $expected.Add('ShowTier/app/assets/JAM Themes.json', 'assets/JAM Themes.json')
    $expected.Add('ShowTier/app/README.md', 'README.md')
    $expected.Add('ShowTier/app/MediaInfo.dll', 'assets/MediaInfo.dll')
    $expected.Add('ShowTier/app/MediaInfo.License.html', 'assets/MediaInfo.License.html')
    $expected.Add('ShowTier/app/docs/screenshots/organizer.png', 'docs/screenshots/organizer.png')
    $expected.Add('ShowTier/app/docs/screenshots/color-themes.png', 'docs/screenshots/color-themes.png')
    $expected.Add('ShowTier/app/docs/screenshots/linux.png', 'docs/screenshots/linux.png')
    # This builder writes a seekable, ASCII-named, classic ZIP. Its local
    # headers (30 bytes), central headers (46) and end record (22) need no
    # extra fields, comments, data descriptors or prepended/appended bytes.
    $expectedLength = 22L
    foreach ($entry in $archive.Entries) {
        if (!$expected.ContainsKey($entry.FullName) -or $entry.Length -le 0) { throw 'Unexpected entry.' }
        $expectedLength += 30 + 46 + 2 * $entry.FullName.Length + $entry.CompressedLength
        $relative = $expected[$entry.FullName]
        [void]$expected.Remove($entry.FullName)
        if (!$relative) { continue } # The privacy scanner checks the compiled executable.
        $source = Get-Item -LiteralPath (Join-Path $root $relative)
        if ($source.Length -ne $entry.Length) { throw 'Unexpected file size.' }
        $stream = $entry.Open()
        try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
        if ($hash -cne (Get-FileHash -LiteralPath $source.FullName -Algorithm SHA256).Hash) {
            throw 'Unexpected support file.'
        }
    }
    if ($expected.Count -or (Get-Item -LiteralPath $zip).Length -ne $expectedLength) {
        throw 'Incomplete package or unexpected metadata.'
    }
    & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File $scanner @options | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Scanner failed.' }
    $digest = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    "Passed package privacy and integrity checks. SHA256 $digest"
} catch {
    # Names inside an invalid archive or errors opening a notes file may be private.
    throw 'Release privacy check failed. Review the ZIP, support files, local settings and any release notes.'
} finally {
    if ($archive) { $archive.Dispose() }
}
