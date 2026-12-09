param([string]$ThemeLibraryPath = (Join-Path $PSScriptRoot '..\..\Themes'))
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$output = Join-Path (Split-Path -Parent $PSScriptRoot) 'Video Library Organizer.exe'
$iconPath = Join-Path ([IO.Path]::GetTempPath()) ("anime-organizer-{0}.ico" -f [Guid]::NewGuid())
$bundlePath = [IO.Path]::ChangeExtension($iconPath, '.json')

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
    $catalog = Get-Content -LiteralPath (Join-Path $ThemeLibraryPath 'catalog.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($catalog.schemaVersion -ne '1.0.0' -or ([version]$catalog.libraryVersion).Major -ne 1) {
        throw 'Unsupported Personal Theme Library release or schema.'
    }
    $schema = Get-Content -LiteralPath (Join-Path $ThemeLibraryPath $catalog.schema) -Raw -Encoding UTF8 | ConvertFrom-Json
    $seenIds = @{}
    $seenVariants = @{}
    $palettes = @(foreach ($entry in $catalog.themes) {
        $palette = Get-Content -LiteralPath (Join-Path $ThemeLibraryPath $entry.path) -Raw -Encoding UTF8 | ConvertFrom-Json
        $variant = "$($palette.familyId)/$($palette.appearance)"
        if ($entry.id -cne $palette.id -or $palette.id -cnotmatch $schema.properties.id.pattern -or
            $palette.familyId -cnotmatch $schema.properties.familyId.pattern -or !$palette.name -or !$palette.description -or
            $palette.schemaVersion -ne $catalog.schemaVersion -or $schema.properties.appearance.enum -cnotcontains $palette.appearance -or
            $seenIds.ContainsKey($entry.id) -or $seenVariants.ContainsKey($variant)) { throw "Invalid theme entry: $($entry.id)" }
        $seenIds[$entry.id] = $seenVariants[$variant] = $true
        foreach ($role in $schema.properties.tokens.required) {
            if ($palette.tokens.$role -cnotmatch $schema.properties.tokens.properties.$role.pattern) { throw "Invalid $role in $($entry.id)" }
        }
        $palette
    })
    $bundle = @{ libraryVersion = $catalog.libraryVersion; schemaVersion = $catalog.schemaVersion; themes = $palettes }
    [IO.File]::WriteAllText($bundlePath, ($bundle | ConvertTo-Json -Depth 8 -Compress))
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
    $arguments += "/resource:$bundlePath,ThemeLibrary.json", "/resource:$PSScriptRoot\ThemePicker.xaml,ThemePicker.xaml"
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
    if (Test-Path -LiteralPath $bundlePath) { Remove-Item -LiteralPath $bundlePath }
}
