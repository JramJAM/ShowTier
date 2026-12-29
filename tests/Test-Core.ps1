# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Compile the same tests that run on Linux against the Windows production core.
param([string]$SecondVolumeDirectory)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = 'Organizer', 'LocalData', 'Preview', 'DuplicateComparison', 'MergePreview', 'MoveHistory',
    'MediaCache', 'MediaMetadata', 'WindowsPath', 'LicenseClick', 'ColorTheme', 'ThemeJson', 'PaletteLibrary' | ForEach-Object { Join-Path $project "src\$_.cs" }
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$folder = Join-Path $temp ('showtier-core-' + [Guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $folder)
try {
    $app = New-Item -ItemType Directory -Path (Join-Path $folder 'app')
    Copy-Item -LiteralPath (Join-Path $project 'assets\MediaInfo.dll') -Destination $app.FullName
    $assets = New-Item -ItemType Directory -Path (Join-Path $app.FullName 'assets')
    Copy-Item -LiteralPath (Join-Path $project 'assets\JAM Themes.json') -Destination $assets.FullName
    $wpf = Join-Path (Split-Path -Parent $compiler) 'WPF'
    $test = Join-Path $folder 'CoreTests.exe'
    & $compiler /nologo /target:exe /platform:x64 /define:CORE_TESTS /reference:System.Xaml.dll /reference:System.Runtime.Serialization.dll `
        "/reference:$wpf\PresentationCore.dll" "/reference:$wpf\PresentationFramework.dll" "/reference:$wpf\WindowsBase.dll" `
        "/out:$test" @sources (Join-Path $PSScriptRoot 'PaletteTests.cs') (Join-Path $PSScriptRoot 'CoreTests.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Core test compilation failed.' }
    if ($SecondVolumeDirectory) {
        $second = Get-Item -LiteralPath $SecondVolumeDirectory
        if (!$second.PSIsContainer -or $second.PSProvider.Name -ne 'FileSystem' -or
            [IO.Path]::GetPathRoot($second.FullName) -eq [IO.Path]::GetPathRoot($temp)) {
            throw 'Choose an existing folder on a different drive from the temporary directory.'
        }
        & $test $second.FullName
    } else {
        & $test
    }
    if ($LASTEXITCODE -ne 0) { throw 'Core tests failed.' }
} finally {
    $resolved = (Resolve-Path -LiteralPath $folder).ProviderPath
    if ([IO.Path]::GetDirectoryName($resolved) -ne $temp -or
        [IO.Path]::GetFileName($resolved) -notmatch '^showtier-core-[a-f0-9]{32}$') {
        throw 'Unexpected core test directory. Cleanup stopped.'
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
    if (Test-Path -LiteralPath $resolved) { throw 'Core test cleanup failed.' }
}
