# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Run in a fresh 64-bit Windows PowerShell process after building the organizer.
param([string]$AppFolder = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\windows\ShowTier'))
$ErrorActionPreference = 'Stop'
if (![Environment]::Is64BitProcess) { throw 'Use 64-bit Windows PowerShell.' }
$support = Join-Path $AppFolder 'app'
$program = Join-Path $AppFolder 'JAM ShowTier.exe'
$expected = Join-Path $support 'MediaInfo.dll'
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$fixture = Join-Path $temp ('organizer-mediainfo-' + [Guid]::NewGuid().ToString('N'))
$originalDirectory = [Environment]::CurrentDirectory
$originalLocation = Get-Location

try {
    [void][IO.Directory]::CreateDirectory($fixture)
    Set-Location -LiteralPath $fixture
    [Environment]::CurrentDirectory = $fixture
    $assembly = [Reflection.Assembly]::LoadFrom($program)
    $metadata = $assembly.GetType('AnimeOrganizer.MediaMetadata', $true)
    $metadata.GetMethod('ValidateAvailability').Invoke($null, $null)

    # One second of silent, mono 16-bit PCM at 8,000 samples per second.
    $wave = [IO.Path]::Combine($fixture, 'silence.wav')
    $writer = [IO.BinaryWriter]::new([IO.File]::Create($wave))
    try {
        $writer.Write([Text.Encoding]::ASCII.GetBytes('RIFF'))
        $writer.Write(16036)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt '))
        $writer.Write(16)
        $writer.Write([int16]1)
        $writer.Write([int16]1)
        $writer.Write(8000)
        $writer.Write(16000)
        $writer.Write([int16]2)
        $writer.Write([int16]16)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('data'))
        $writer.Write(16000)
        $writer.Write([byte[]]::new(16000))
    } finally { $writer.Dispose() }

    $read = $metadata.GetMethod('ReadDurationMilliseconds')
    if ($read.Invoke($null, @($wave)) -ne 1000) { throw 'Expected a duration of 1,000 milliseconds.' }
    $invalid = [IO.Path]::Combine($fixture, 'invalid.wav')
    [IO.File]::WriteAllText($invalid, 'Invalid audio')
    if ($null -ne $read.Invoke($null, @($invalid))) { throw 'Invalid audio should have no duration.' }

    $modules = @([Diagnostics.Process]::GetCurrentProcess().Modules | Where-Object ModuleName -eq 'MediaInfo.dll')
    if ($modules.Count -ne 1 -or $modules[0].FileName -ne $expected) {
        throw 'The organizer must load only the bundled app\MediaInfo.dll.'
    }
} finally {
    Set-Location -LiteralPath $originalLocation.Path
    [Environment]::CurrentDirectory = $originalDirectory
    if (Test-Path -LiteralPath $fixture) {
        $resolved = (Resolve-Path -LiteralPath $fixture).ProviderPath
        if ([IO.Path]::GetDirectoryName($resolved) -ne $temp -or
            [IO.Path]::GetFileName($resolved) -notmatch '^organizer-mediainfo-[a-f0-9]{32}$') {
            throw 'Unexpected MediaInfo test directory. Cleanup stopped.'
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
        if (Test-Path -LiteralPath $resolved) { throw 'MediaInfo test cleanup failed.' }
    }
}
Write-Output 'Passed bundled MediaInfo location, WAV duration and invalid audio checks from a separate working directory.'
