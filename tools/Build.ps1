# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Run in a fresh Windows PowerShell process. Package only the files built here.
param(
    [switch]$Package,
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'src'
$product = 'JAM ShowTier'
$portableFolder = 'ShowTier'
if (!$PSBoundParameters.ContainsKey('OutputDirectory')) {
    $folder = if ($Package) { 'dist\packages' } else { 'dist\windows' }
    $OutputDirectory = Join-Path $root $folder
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
}
$destination = Get-Item -LiteralPath $OutputDirectory -Force
if (!$destination.PSIsContainer) { throw 'Choose an existing output directory.' }
$leaf = if ($Package) { "$product-Windows-$(Get-Date -Format yyyyMMdd).zip" } else { $portableFolder }
$target = Join-Path $destination.FullName $leaf
if (Test-Path -LiteralPath $target) { throw 'Output already exists. Choose a fresh folder with -OutputDirectory.' }
$name = '.organizer-' + [guid]::NewGuid().ToString('N')
$work = Join-Path $destination.FullName $name
if (Test-Path -LiteralPath $work) { throw 'Build workspace already exists.' }
$stage = Join-Path $work $portableFolder
$support = Join-Path $stage 'app'
$output = Join-Path $stage "$product.exe"
$iconPath = Join-Path $work 'Organizer.ico'

function Build-Executable {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $wpf = Join-Path $framework 'WPF'

    Add-Type -AssemblyName System.Drawing
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class OrganizerIconHandle {
    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr icon);
}
'@

    $bitmap = New-Object Drawing.Bitmap 48,48
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $icon = $null
    $handle = [IntPtr]::Zero
    try {
        $graphics.Clear([Drawing.SystemColors]::Highlight)
        $ink = [Drawing.SystemBrushes]::HighlightText
        $graphics.FillRectangle($ink, 10, 12, 28, 5)
        $graphics.FillRectangle($ink, 13, 21, 22, 5)
        $graphics.FillRectangle($ink, 17, 30, 14, 5)
        $handle = $bitmap.GetHicon()
        $icon = [Drawing.Icon]::FromHandle($handle)
        $stream = [IO.File]::Create($iconPath)
        try { $icon.Save($stream) }
        finally { $stream.Dispose() }

        $references = @(
            (Join-Path $wpf 'PresentationCore.dll')
            (Join-Path $wpf 'PresentationFramework.dll')
            (Join-Path $wpf 'WindowsBase.dll')
            (Join-Path $wpf 'UIAutomationTypes.dll')
            (Join-Path $framework 'System.Xaml.dll')
            (Join-Path $framework 'System.Web.Extensions.dll')
            (Join-Path $framework 'System.Runtime.Serialization.dll')
            (Join-Path $framework 'System.Windows.Forms.dll')
            (Join-Path $framework 'System.Runtime.dll')
            (Join-Path $framework 'System.Runtime.InteropServices.WindowsRuntime.dll')
            (Join-Path $framework 'System.Runtime.WindowsRuntime.dll')
            (Join-Path $env:WINDIR 'System32\WinMetadata\Windows.Foundation.winmd')
            (Join-Path $env:WINDIR 'System32\WinMetadata\Windows.UI.winmd')
        )
        $arguments = @('/nologo', '/target:winexe', '/optimize+', '/platform:x64', "/out:$output", "/win32icon:$iconPath",
            "/resource:$iconPath,Organizer.ico", "/resource:$src\MainWindow.xaml,MainWindow.xaml",
            "/resource:$src\ThemeGallery.xaml,ThemeGallery.xaml",
            "/resource:$src\ThemeManager.xaml,ThemeManager.xaml", "/resource:$root\LICENSE,ShowTier.LICENSE")
        $arguments += $references | ForEach-Object { "/reference:$_" }
        $arguments += Get-ChildItem -LiteralPath $src -Filter '*.cs' | ForEach-Object FullName
        & (Join-Path $framework 'csc.exe') @arguments
        if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }
    }
    finally {
        if ($null -ne $icon) { $icon.Dispose() }
        if ($handle -ne [IntPtr]::Zero) { [void][OrganizerIconHandle]::DestroyIcon($handle) }
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

try {
    if ($Package) {
        $scanner = Join-Path $root '.githooks\Check-Privacy.ps1'
        & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File $scanner -Action Source -SourceRoot $root | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Source privacy check failed. No package was created.' }
    }
    [void][IO.Directory]::CreateDirectory((Join-Path $support 'assets'))
    Copy-Item -LiteralPath (Join-Path $root 'assets\JAM Themes.json') -Destination (Join-Path $support 'assets')
    foreach ($file in 'MediaInfo.dll','MediaInfo.License.html') {
        Copy-Item -LiteralPath (Join-Path $root "assets\$file") -Destination $support
    }
    if ((Get-FileHash -LiteralPath (Join-Path $support 'MediaInfo.dll')).Hash -ne
        '8AA4687977E8624DC78504D83C51BEC9FC6CA6A1DF01444FB51D0B61F4C8B29C') {
        throw 'Unexpected MediaInfo library. Restore the reviewed dependency.'
    }
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $support
    Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $support
    $images = Join-Path $support 'docs\screenshots'
    [void][IO.Directory]::CreateDirectory($images)
    foreach ($imageName in 'organizer.png','color-themes.png','linux.png') {
        Copy-Item -LiteralPath (Join-Path $root "docs\screenshots\$imageName") -Destination $images
    }
    Build-Executable
    if ($Package) {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = Join-Path $work $leaf
        # Windows PowerShell otherwise uses backslashes inside archive names.
        $archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
        try {
            foreach ($file in Get-ChildItem -LiteralPath $stage -File -Recurse -Force) {
                $entry = $file.FullName.Substring($work.Length + 1).Replace('\', '/')
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry)
            }
        } finally { $archive.Dispose() }
        & (Join-Path $PSScriptRoot 'Test-ReleasePrivacy.ps1') -PackagePath $zip | Out-Null
        [IO.File]::Move($zip, $target)
    } else {
        [IO.Directory]::Move($stage, $target)
    }
    Get-Item -LiteralPath $target
} finally {
    if (Test-Path -LiteralPath $work) {
        $item = Get-Item -LiteralPath $work -Force
        if ($item.FullName -ne [IO.Path]::Combine($destination.FullName,$name) -or
            ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected build workspace.' }
        Remove-Item -LiteralPath $item.FullName -Recurse -Force
        if (Test-Path -LiteralPath $work) { throw 'Build workspace remains.' }
    }
}
