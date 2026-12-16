# Run in 64-bit Windows PowerShell (-STA) after building the executable.
param([string]$VerifySavedMode, [string]$AppearancePath, [string]$AppFolder = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\windows\Video Library Organizer'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class AppearanceNotification {
    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
}
'@
$path = Join-Path $AppFolder 'Video Library Organizer.exe'
$assembly = [Reflection.Assembly]::LoadFrom($path)
$theme = $assembly.GetType('AnimeOrganizer.SystemAppearance')
$instanceFlags = [Reflection.BindingFlags]'Instance, NonPublic'
$apply = $theme.GetMethod('ApplyWindows', $instanceFlags)
$system = [Windows.UI.ViewManagement.UISettings,Windows.UI.ViewManagement,ContentType=WindowsRuntime]::new()
$app = New-Object Windows.Application
if (!$VerifySavedMode) {
    $AppearancePath = Join-Path ([IO.Path]::GetTempPath()) ("organizer-appearance-{0}.json" -f [Guid]::NewGuid())
}
$assembly.GetType('AnimeOrganizer.Settings').GetField('FilePath').SetValue($null, (Join-Path "$AppearancePath.data" 'presets.json'))
$constructor = $assembly.GetType('AnimeOrganizer.MainWindow').GetConstructor(
    [Reflection.BindingFlags]'NonPublic, Instance', $null, [Type[]]@([string]), $null)
$controller = $constructor.Invoke(@($AppearancePath))
$appearance = $controller.GetType().GetField('appearance', $instanceFlags).GetValue($controller)
$main = $controller.Window
$main.WindowStartupLocation = 'Manual'
$main.Left = -16000
$main.ShowActivated = $false

function Assert($condition, $description) {
    if (!$condition) { throw "Failed: $description" }
}
function Pump {
    $main.Dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $main.UpdateLayout()
}

function CheckModal($title, [scriptblock]$open) {
    $result = @{ Error = $null; Opened = $false }
    [void]$main.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
        $window = $main.OwnedWindows | Where-Object { $_.IsVisible -and $_ -ne $dialog } | Select-Object -Last 1
        try {
            Assert ($window.Title -eq $title) "expected $title, opened $($window.Title)"
            $result.Opened = $true
            Assert ($window.Background.Color -eq $main.Background.Color) "$title background"
            Assert ($window.Foreground.Color -eq $main.Foreground.Color) "$title foreground"
        } catch { $result.Error = $_ } finally { if ($window) { $window.Close() } }
    })
    & $open
    if ($result.Error) { throw $result.Error }
    Assert $result.Opened "$title opened"
}

$button = $main.FindName('AppearanceButton')
$follow = $button.ContextMenu.Items[0]
function CheckRestart($mode) {
    & powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -STA -File $PSCommandPath -VerifySavedMode $mode -AppearancePath $AppearancePath -AppFolder $AppFolder
    Assert ($LASTEXITCODE -eq 0) "fresh process restored $mode mode"
}
function AssertMode([bool]$dark) {
    $glyph = if ($dark) { [char]0xe708 } else { [char]0xe706 }
    $action = if ($dark) { 'Switch to light mode' } else { 'Switch to dark mode' }
    Assert ($main.FindResource('DarkFrame') -eq $dark) 'selected window mode'
    Assert (($main.Background.Color.R -lt $main.Foreground.Color.R) -eq $dark) 'selected window colors'
    Assert ($button.Content -eq [string]$glyph) 'current mode icon'
    Assert ([Windows.Automation.AutomationProperties]::GetName($button) -eq $action) 'accessible toggle action'
}

if ($VerifySavedMode) {
    try {
        $main.Show()
        Pump
        if ($VerifySavedMode -eq 'Windows') {
            Assert (!$follow.IsEnabled) 'no manual override'
            AssertMode ($system.GetColorValue('Background').R -lt $system.GetColorValue('Foreground').R)
        } else {
            Assert $follow.IsEnabled 'manual override restored'
            AssertMode ($VerifySavedMode -eq 'Dark')
        }
    } finally { $main.Close() }
    return
}

try {
    $main.Show()
    Assert (!$main.FindName('ThemesButton')) 'only the mode toggle remains'
    Assert (!($assembly.GetManifestResourceNames() -match 'Theme')) 'no bundled picker or catalog'
    $review = $assembly.GetType('AnimeOrganizer.ReviewWindows')
    $table = $review.GetMethod('Table').Invoke($null, @('Comparison'))
    $dialog = $review.GetMethod('Dialog').Invoke($null, @($main, 'Comparison', $table, 800, 500))
    $dialog.WindowStartupLocation = 'Manual'
    $dialog.Left = -16000
    $dialog.ShowActivated = $false
    $dialog.Show()
    $grid = $main.FindName('ResultGrid')
    $row = [Activator]::CreateInstance($assembly.GetType('AnimeOrganizer.Row'), $true)
    $row.Show = 'Test duplicate'
    $row.HasDuplicateFolder = $true
    $empty = [Activator]::CreateInstance($row.GetType(), $true)
    $empty.Show = 'Empty duplicate'
    $empty.IsEmptyFolder = $empty.HasDuplicateFolder = $true
    $grid.ItemsSource = @($row, $empty)
    $grid.SelectedItem = $row
    $grid.UpdateLayout()
    $actual = $system.GetColorValue('Accent')
    $nativeAccent = [Windows.Media.Color]::FromRgb($actual.R, $actual.G, $actual.B)
    $original = $main.Background.Color
    if (![Windows.SystemParameters]::HighContrast) {
        Assert ($main.FindResource('Selection').Color -eq $nativeAccent) 'accent from Windows UISettings'
    }
    # Exercise the same resource factory and open controls without altering the user's entire desktop.
    foreach ($case in @(
        @('Light', 'White', 'Black', 'RoyalBlue', 'Navy', $false, 1.0),
        @('Dark', 'Black', 'White', 'RoyalBlue', 'SkyBlue', $false, 1.0),
        @('Accent change', 'Black', 'White', 'Gold', 'PaleGoldenrod', $false, 1.0),
        @('Contrast and enlarged text', 'Black', 'White', 'Gold', 'PaleGoldenrod', $true, 1.5)
    )) {
        $name, $background, $foreground, $accent, $variant, $contrast, $scale = $case
        $apply.Invoke($appearance, @([Windows.Media.Color]$background, [Windows.Media.Color]$foreground,
            [Windows.Media.Color]$accent, [Windows.Media.Color]$variant, [Windows.Media.Color]$variant,
            $contrast, $scale, $false, $false))
        Pump
        $resources = $main.Resources.MergedDictionaries[0]
        $expectedWindow = if ($contrast) { [Windows.SystemColors]::WindowColor } else { [Windows.Media.Color]$background }
        $expectedAccent = if ($contrast) { [Windows.SystemColors]::HighlightColor } else { [Windows.Media.Color]$accent }
        Assert ($resources['WindowSurface'].Color -eq $expectedWindow) "$name system background"
        Assert ($resources['Selection'].Color -eq $expectedAccent) "$name system accent or highlight"
        Assert ($main.Background.Color -eq $resources['WindowSurface'].Color) "$name main window"
        Assert ($dialog.Background.Color -eq $main.Background.Color) "$name open dialog"
        Assert ($table.RowBackground.Color -eq $resources['Surface'].Color) "$name dialog rows"
        Assert ($main.FindName('ScanButton').Background.Color -eq $resources['Selection'].Color) "$name primary button"
        Assert ($grid.SelectedItem -eq $row) "$name preserved selection"
        $duplicate = $grid.ItemContainerGenerator.ContainerFromIndex(0)
        $collision = $grid.ItemContainerGenerator.ContainerFromIndex(1)
        Assert ($duplicate.Background.Color -eq $resources['DuplicateRow'].Color) "$name duplicate highlight"
        Assert ($collision.Background.Color -eq $resources['ConflictRow'].Color) "$name empty duplicate precedence"
        $menu = $duplicate.ContextMenu
        Assert ($menu.Background.Color -eq $resources['PopupSurface'].Color) "$name row context menu"
        $picker = $main.FindName('ModePicker')
        $picker.IsDropDownOpen = $true
        Pump
        Assert ($picker.ItemContainerGenerator.ContainerFromIndex(0).Foreground.Color -eq $resources['Text'].Color -or
            $picker.ItemContainerGenerator.ContainerFromIndex(0).Foreground.Color -eq $resources['SelectionText'].Color) "$name dropdown"
        $picker.IsDropDownOpen = $false
        if ($contrast) {
            Assert (!$button.IsEnabled) 'contrast theme takes precedence over the mode button'
            Assert ($main.Foreground.Color -eq [Windows.SystemColors]::WindowTextColor) 'system contrast text'
            Assert ($main.FindResource('SelectionText').Color -eq [Windows.SystemColors]::HighlightTextColor) 'system contrast selection'
            Assert ($main.FindResource('ContrastLabelVisibility') -eq 'Visible') 'non-color status cues'
            Assert ($main.Content.Content.LayoutTransform.ScaleX -eq $scale) 'system text magnification'
            Assert (!$main.FindName('BusyIndicator').IsIndeterminate) 'reduced motion'
        }
        Write-Output "Passed $name"
    }
    $hwnd = [Windows.Interop.WindowInteropHelper]::new($main).Handle
    [void][AppearanceNotification]::SendMessage($hwnd, 0x1a, [IntPtr]::Zero, [IntPtr]::Zero)
    Pump
    Assert ($main.Background.Color -eq $original) 'Windows settings broadcast restored live appearance'
    Assert ($main.FindResource('TextScale') -eq $system.TextScaleFactor) 'Windows text scale'
    Assert ($main.FindResource('AdvancedEffects') -eq ($system.AdvancedEffectsEnabled -and ![Windows.SystemParameters]::HighContrast)) 'Windows transparency preference'
    Write-Output 'Passed live Windows settings notification, transparency and text scale'
    CheckModal 'Save library preset' { [void]$controller.GetType().GetMethod('PromptName',$instanceFlags).Invoke($controller,@('Test')) }
    CheckModal 'Move history' { $main.FindName('HistoryButton').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent)) }
    CheckModal 'Confirmation' { [void]$review.GetMethod('Prompt',[Reflection.BindingFlags]'Static, NonPublic').Invoke(
        $null,@($main,'Test message','Confirmation',$true)) }
    $rowType = $assembly.GetType('AnimeOrganizer.Row')
    $row = [Activator]::CreateInstance($rowType,$true)
    $row.Show = 'Test show'
    $criteria = $assembly.GetType('AnimeOrganizer.TierCriteria').GetField('DefaultSize').GetValue($null)
    $mode = [Enum]::ToObject($assembly.GetType('AnimeOrganizer.SortingMode'),0)
    CheckModal 'Scan decision' { $review.GetMethod('Explain').Invoke($null,@($main,$row,$mode,$criteria)) }
    $compare = $assembly.GetType('AnimeOrganizer.ComparisonWindow').GetConstructors()[0]
    $rows = [Array]::CreateInstance($rowType,0)
    foreach ($merge in $false,$true) {
        $comparison = $compare.Invoke(@($main,$row,$rows,$null,$merge))
        $title = if ($merge) { 'Preview duplicate merge' } else { 'Compare show folders' }
        CheckModal $title { $comparison.Show() }
    }
    Write-Output 'Passed preset, history, confirmation, decision and comparison dialogs'
    if (![Windows.SystemParameters]::HighContrast) {
        $nativeBackground = $system.GetColorValue('Background')
        $dark = $nativeBackground.R -lt $system.GetColorValue('Foreground').R
        AssertMode $dark
        Assert (!(Test-Path -LiteralPath $AppearancePath)) 'first launch follows Windows without saving an override'
        $body = $main.Content
        if ($body -is [Windows.Controls.ScrollViewer]) { $body = $body.Content }
        $corner = $button.TranslatePoint([Windows.Point]::new($button.ActualWidth, $button.ActualHeight), $body)
        Assert (($body.ActualWidth - $corner.X) -in 0..32 -and
            ($body.ActualHeight - $corner.Y) -in 0..24) 'button in bottom right corner'
        foreach ($click in 1..2) {
            $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            [void][AppearanceNotification]::SendMessage($hwnd, 0x1a, [IntPtr]::Zero, [IntPtr]::Zero)
            Pump
            $dark = !$dark
            AssertMode $dark
            Assert ($dialog.Background.Color -eq $main.Background.Color) 'open dialog follows toggle'
            Assert ($main.FindResource('Selection').Color -eq $nativeAccent) 'toggle keeps Windows accent'
            $mode = if ($dark) { 'Dark' } else { 'Light' }
            CheckRestart $mode
            Write-Output "Passed $mode mode toggle and restart"
        }
        $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
        Assert $follow.IsEnabled 'can return to Windows mode'
        $follow.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
        Pump
        AssertMode $dark
        CheckRestart 'Windows'
        [IO.File]::WriteAllText($AppearancePath, '"concrete-sage"')
        CheckRestart 'Windows'
        [IO.File]::WriteAllText($AppearancePath, 'true')
        CheckRestart 'Dark'
        [IO.File]::WriteAllText($AppearancePath, 'false')
        CheckRestart 'Light'
        Write-Output 'Passed Follow Windows, retired selection fallback and legacy light/dark preferences'
    }
} finally {
    if ($dialog) { $dialog.Close() }
    $main.Close()
    if (Test-Path -LiteralPath $AppearancePath) { Remove-Item -LiteralPath $AppearancePath }
}
