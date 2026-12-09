# Run in Windows PowerShell -STA after building. Preferences and previews use disposable paths.
param([string]$PreferenceFile, [string]$ExpectedTheme)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$exe = Join-Path (Split-Path $PSScriptRoot) 'Video Library Organizer.exe'
$assembly = [Reflection.Assembly]::LoadFrom($exe)
$instance = [Reflection.BindingFlags]'Instance, NonPublic'
$reader = New-Object IO.StreamReader ($assembly.GetManifestResourceStream('ThemeLibrary.json'))
try { $bundle = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
$type = $assembly.GetType('AnimeOrganizer.MainWindow')
$constructor = $type.GetConstructor($instance, $null, [Type[]]@([string]), $null)
if (!$ExpectedTheme) {
    $PreferenceFile = Join-Path ([IO.Path]::GetTempPath()) ("organizer-theme-{0}.json" -f [Guid]::NewGuid())
}
$app = New-Object Windows.Application
$controller = $constructor.Invoke(@($PreferenceFile))
$main = $controller.Window
$appearance = $type.GetField('appearance',$instance).GetValue($controller)
$main.WindowStartupLocation = 'Manual'
$main.Left = -16000
$main.ShowActivated = $false
function Assert($ok, $message) { if (!$ok) { throw "Failed: $message" } }
function Idle { $main.Dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::ApplicationIdle) }
function Click($control) { $control.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent)) }
function Set-WindowsSample([bool]$dark, [bool]$contrast = $false) {
    $bg = [Windows.Media.Colors]::White
    $fg = [Windows.Media.Colors]::Black
    if ($dark) { $bg,$fg = $fg,$bg }
    $appearance.GetType().GetMethod('ApplyWindows',$instance).Invoke($appearance,@(
        $bg,$fg,[Windows.Media.Colors]::Teal,[Windows.Media.Colors]::Cyan,[Windows.Media.Colors]::DarkCyan,
        $contrast,1.0,$true,$false))
    Idle
}
function AssertPalette($window, $p) {
    foreach ($pair in @{
        WindowSurface='background'; Surface='surface'; PopupSurface='surfaceElevated'; InputSurface='surfaceSecondary'
        Text='textPrimary'; SecondaryInk='textSecondary'; Muted='textSecondaryAccessible'; DisabledText='textDisabled'
        SurfaceBorder='border'; InputBorder='borderStrong'; Selection='accentPrimary'; ActionHover='accentHover'
        ActionPressed='accentActive'; SelectionText='accentForeground'; AccentDetail='accentSecondary'; AccentEdge='focusRing'
        OptionSelection='selectionBackground'; SuccessText='success'; WarningText='warning'; ErrorText='error'; InfoText='information'
    }.GetEnumerator()) {
        Assert ($window.FindResource($pair.Key).Color -eq [Windows.Media.Color]$p.tokens.($pair.Value)) "$($p.name) $($pair.Value)"
    }
    $overlay = $p.tokens.overlay
    Assert ($window.FindResource('ModalOverlay').Color.ToString() -eq ('#' + $overlay.Substring(7) + $overlay.Substring(1,6))) 'overlay alpha'
    Assert ($window.Background.Color -eq [Windows.Media.Color]$p.tokens.background) 'applied window background'
    Assert ($window.Foreground.Color -eq [Windows.Media.Color]$p.tokens.textPrimary) 'applied window text'
}
function CheckModal($title, [scriptblock]$open, [scriptblock]$inspect) {
    $result = @{ Error = $null; Opened = $false }
    [void]$main.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
        $window = @($main.OwnedWindows | Where-Object IsVisible) | Select-Object -Last 1
        try {
            Assert ($window.Title -eq $title) "expected $title, opened $($window.Title)"
            $result.Opened = $true
            & $inspect $window
        } catch { $result.Error = $_ } finally { if ($window) { $window.Close() } }
    })
    & $open
    if ($result.Error) { throw $result.Error }
    Assert $result.Opened "$title opened"
}

try {
    $main.Show()
    Idle
    if ($ExpectedTheme) {
        $p = $bundle.themes | Where-Object id -eq $ExpectedTheme
        if ($p) { AssertPalette $main $p }
        else {
            $system = [Windows.UI.ViewManagement.UISettings,Windows.UI.ViewManagement,ContentType=WindowsRuntime]::new()
            $accent = $system.GetColorValue('Accent')
            Assert ($main.FindResource('Selection').Color -eq [Windows.Media.Color]::FromRgb($accent.R,$accent.G,$accent.B)) 'restored Windows palette'
            $dark = $system.GetColorValue('Background').R -lt $system.GetColorValue('Foreground').R
            if ($ExpectedTheme -in 'system:dark','system:light') { $dark = $ExpectedTheme -eq 'system:dark' }
            Assert ($main.FindResource('DarkFrame') -eq $dark) 'restored Windows mode'
        }
        return
    }
    if ([Windows.SystemParameters]::HighContrast) { Write-Output 'Windows contrast theme is active. Fixed palette color checks skipped.'; return }
    $openPicker = { Click $main.FindName('ThemesButton') }
    $initial = $main.Background.Color
    CheckModal 'Appearance' $openPicker {
        param($window)
        $cards = $window.Content.FindName('ThemeCards')
        Assert ($cards.Items[0].IsSelected) 'new install selects System Default'
        foreach ($dark in $false,$true) {
            Set-WindowsSample $dark
            Assert ($main.FindResource('DarkFrame') -eq $dark) 'System Default follows Windows app mode'
            Assert ($window.FindResource('Selection').Color -eq [Windows.Media.Colors]::Teal) 'System Default follows Windows accent'
        }
        foreach ($p in $bundle.themes) {
            $card = $cards.Items | Where-Object { $_.Content.Id -eq $p.id }
            Assert ($card.Content.Name -eq $p.name -and $card.Content.Description -eq $p.description) 'catalog card metadata'
            $cards.SelectedItem = $card
            Idle
            AssertPalette $main $p
            AssertPalette $window $p
            Assert ($card.Template.FindName('Check',$card).Visibility -eq 'Visible') 'selected indicator'
            Assert ($card.FindResource('SampleSelection').Color -eq [Windows.Media.Color]$p.tokens.accentPrimary) 'card swatch'
            Assert ($main.FindName('GigasPath').Background.Color -eq [Windows.Media.Color]$p.tokens.surfaceSecondary) 'input surface'
            Assert ($main.FindName('ScanButton').Background.Color -eq [Windows.Media.Color]$p.tokens.accentPrimary) 'primary action'
            Set-WindowsSample ($p.appearance -ne 'dark')
            AssertPalette $main $p
        }
        foreach ($family in $bundle.themes | Group-Object familyId | Where-Object Count -eq 2) {
            $cards.SelectedItem = $cards.Items | Where-Object { $_.Content.Id -eq ('family:' + $family.Name) }
            foreach ($dark in $false,$true) {
                Set-WindowsSample $dark
                $variant = if ($dark) { 'dark' } else { 'light' }
                AssertPalette $main ($family.Group | Where-Object appearance -eq $variant)
                Assert ($cards.SelectedItem.Content.Id -eq ('family:' + $family.Name)) 'family selection survives Windows change'
            }
        }
        $cards.SelectedIndex = 1
        Set-WindowsSample $true $true
        Assert (!$main.FindName('AppearanceButton').IsEnabled) 'contrast overrides custom mode'
        Assert ($window.Background.Color -eq [Windows.SystemColors]::WindowColor) 'contrast overrides custom colors'
        Set-WindowsSample $false
        AssertPalette $main $bundle.themes[0]
        $cards.SelectedIndex = 0
        Idle
        Assert ($main.Background.Color -eq $initial) 'cleared custom palette'
        $cards.SelectedIndex = 1
    }
    $p = $bundle.themes[0]
    Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ThemeBroadcast {
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
}
'@
    $hwnd = [Windows.Interop.WindowInteropHelper]::new($main).Handle
    [void][ThemeBroadcast]::SendMessage($hwnd,0x1a,[IntPtr]::Zero,[IntPtr]::Zero)
    Idle
    AssertPalette $main $p
    CheckModal 'Appearance' $openPicker {
        param($window)
        $cards = $window.Content.FindName('ThemeCards')
        Assert ($cards.SelectedItem.Content.Id -eq $p.id) 'reopened selection'
    }
    function Restart($id) {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File $PSCommandPath -PreferenceFile $PreferenceFile -ExpectedTheme $id
        Assert ($LASTEXITCODE -eq 0) "restart with $id"
    }
    Restart $p.id
    $inspect = { param($window) AssertPalette $window $p }
    CheckModal 'Save library preset' { [void]$type.GetMethod('PromptName',$instance).Invoke($controller,@('Test')) } $inspect
    CheckModal 'Move history' { Click $main.FindName('HistoryButton') } $inspect
    $review = $assembly.GetType('AnimeOrganizer.ReviewWindows')
    CheckModal 'Confirmation' { [void]$review.GetMethod('Prompt',[Reflection.BindingFlags]'Static, NonPublic').Invoke(
        $null,@($main,'Test message','Confirmation',$true)) } $inspect
    $rowType = $assembly.GetType('AnimeOrganizer.Row')
    $row = [Activator]::CreateInstance($rowType,$true)
    $row.Show = 'Test show'
    $criteria = $assembly.GetType('AnimeOrganizer.TierCriteria').GetField('DefaultSize').GetValue($null)
    $mode = [Enum]::ToObject($assembly.GetType('AnimeOrganizer.SortingMode'),0)
    CheckModal 'Scan decision' { $review.GetMethod('Explain').Invoke($null,@($main,$row,$mode,$criteria)) } $inspect
    $compare = $assembly.GetType('AnimeOrganizer.ComparisonWindow').GetConstructors()[0]
    $rows = [Array]::CreateInstance($rowType,0)
    foreach ($merge in $false,$true) {
        $comparison = $compare.Invoke(@($main,$row,$rows,$null,$merge))
        $title = if ($merge) { 'Preview duplicate merge' } else { 'Compare show folders' }
        CheckModal $title { $comparison.Show() } $inspect
    }
    Click $main.FindName('AppearanceButton')
    Assert (!$main.TryFindResource('CustomCaption') -or $bundle.themes.Where({$_.familyId -eq $p.familyId}).Count -gt 1) 'manual mode toggle'
    CheckModal 'Appearance' $openPicker { param($window) $window.Content.FindName('ThemeCards').SelectedIndex = 0 }
    Restart 'system:default'
    [IO.File]::WriteAllText($PreferenceFile,'"missing-palette"')
    Restart 'system:default'
    [IO.File]::WriteAllText($PreferenceFile,'true')
    Restart 'system:dark'
    [IO.File]::WriteAllText($PreferenceFile,'false')
    Restart 'system:light'
    Write-Output "Passed $($bundle.themes.Count) catalog cards, live switching, 22 tokens, owned screens, restart, legacy preferences and missing ID fallback"
} finally {
    $main.Close()
    if (!$ExpectedTheme -and (Test-Path -LiteralPath $PreferenceFile)) { Remove-Item -LiteralPath $PreferenceFile }
}
