$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$data = Split-Path -Parent $PSScriptRoot
$output = Join-Path (Split-Path -Parent $data) 'Video Library Organizer.exe'
$iconPath = Join-Path ([IO.Path]::GetTempPath()) ("anime-organizer-{0}.ico" -f [Guid]::NewGuid())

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
        (Join-Path $framework 'System.Runtime.Serialization.dll')
        (Join-Path $framework 'System.Windows.Forms.dll')
        (Join-Path $framework 'System.Runtime.dll')
        (Join-Path $framework 'System.Runtime.InteropServices.WindowsRuntime.dll')
        (Join-Path $framework 'System.Runtime.WindowsRuntime.dll')
        (Join-Path $env:WINDIR 'System32\WinMetadata\Windows.Foundation.winmd')
        (Join-Path $env:WINDIR 'System32\WinMetadata\Windows.UI.winmd')
    )
    $arguments = @('/nologo', '/target:winexe', '/optimize+', '/platform:x64', "/out:$output", "/win32icon:$iconPath",
        "/resource:$iconPath,Organizer.ico", "/resource:$PSScriptRoot\MainWindow.xaml,MainWindow.xaml")
    $arguments += $references | ForEach-Object { "/reference:$_" }
    $arguments += Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | ForEach-Object FullName
    & (Join-Path $framework 'csc.exe') @arguments
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }
    Get-Item -LiteralPath $output
}
finally {
    if ($null -ne $icon) { $icon.Dispose() }
    if ($handle -ne [IntPtr]::Zero) { [void][OrganizerIconHandle]::DestroyIcon($handle) }
    $graphics.Dispose()
    $bitmap.Dispose()
    if (Test-Path -LiteralPath $iconPath) { Remove-Item -LiteralPath $iconPath }
}
