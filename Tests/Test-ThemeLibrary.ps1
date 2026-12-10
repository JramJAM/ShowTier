# Run in Windows PowerShell -STA after building. Preferences and previews use disposable paths.
param([string]$PreferenceFile, [string]$ExpectedTheme)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$exe = Join-Path (Split-Path $PSScriptRoot) 'Video Library Organizer.exe'
$assembly = [Reflection.Assembly]::LoadFrom($exe)
$instance = [Reflection.BindingFlags]'Instance, NonPublic'
$reader = New-Object IO.StreamReader ($assembly.GetManifestResourceStream('ThemeLibrary.json'))
try { $embedded = $reader.ReadToEnd() } finally { $reader.Dispose() }
$source = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path (Split-Path $PSScriptRoot) 'Source/ThemeCatalog/modern-color-schemes-2.0.0.json')
if ($source -cne $embedded) { throw 'The embedded collection differs from the bundled source file.' }
if ($embedded -match '"sourceUrl"\s*:|https?://') { throw 'The embedded theme collection contains a source URL.' }
$bundle = $source | ConvertFrom-Json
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
function RoleColor($p, $role) {
    return [Windows.Media.Color]$p.swatches.($p.roles.$role)
}
function AssertPalette($window, $p) {
    foreach ($pair in @{
        WindowSurface='appBackground'; HeaderSurface='navigationBackground'; HeaderText='navigationText'
        Surface='surface'; AlternateRow='alternateSurface'; PopupSurface='elevatedSurface'
        Text='primaryText'; Muted='secondaryText'; DisabledText='disabledText'; SurfaceBorder='decorativeBorder'
        ControlBorder='controlBorder'; SelectedBorder='selectedBorder'; AccentEdge='focusIndicator'
        Selection='primaryAction'; SelectionText='onPrimaryAction'; ActionHover='primaryHover'; HoverText='onPrimaryHover'
        ActionPressed='primaryPressed'; PressedText='onPrimaryPressed'; ButtonSurface='secondaryAction'; ButtonText='onSecondaryAction'
        InputSurface='inputBackground'; InputText='inputText'; InputBorder='inputBorder'; OptionSelection='selectedBackground'
        OptionText='selectedForeground'; AccentDetail='graphicAccent'; SuccessText='successForeground'; StatusMoved='successBackground'
        WarningText='warningForeground'; StatusReview='warningBackground'; ErrorText='errorForeground'; StatusFailed='errorBackground'
        InfoText='informationForeground'; StatusMove='informationBackground'
    }.GetEnumerator()) {
        Assert ($window.FindResource($pair.Key).Color -eq (RoleColor $p $pair.Value)) "$($p.name) $($pair.Value)"
    }
    $overlay = RoleColor $p 'modalScrim'
    $overlay.A = [Convert]::ToByte(255 * $p.treatments.scrimOpacity)
    Assert ($window.FindResource('ModalOverlay').Color -eq $overlay) 'overlay color and opacity'
    Assert ($window.Background.Color -eq (RoleColor $p 'appBackground')) 'applied window background'
    Assert ($window.Foreground.Color -eq (RoleColor $p 'primaryText')) 'applied window text'
    Assert ($window.FindResource('DarkFrame') -eq ($p.appearance -eq 'dark')) 'palette title bar mode'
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

function CheckButtonStates($button, $p) {
    # Drive WPF's state properties on the off-screen window without moving the user's pointer.
    $hover = [Windows.UIElement].GetField('IsMouseOverPropertyKey','NonPublic, Static').GetValue($null)
    $press = [Windows.Controls.Primitives.ButtonBase].GetProperty('IsPressed').GetSetMethod($true)
    $button.SetValue($hover, $true)
    Assert ($button.Foreground.Color -eq (RoleColor $p 'onPrimaryHover')) 'hover foreground'
    Assert ($button.Background.Color -eq (RoleColor $p 'primaryHover')) 'hover background'
    Assert ($button.Template.FindName('Underline',$button).Visibility -eq 'Visible') 'hover underline'
    $press.Invoke($button,@($true))
    Assert ($button.Foreground.Color -eq (RoleColor $p 'onPrimaryPressed')) 'pressed foreground'
    Assert ($button.Background.Color -eq (RoleColor $p 'primaryPressed')) 'pressed background'
    Assert ($button.Template.FindName('Inset',$button).Visibility -eq 'Visible') 'pressed inset outline'
    $press.Invoke($button,@($false))
    $button.SetValue($hover, $false)
    $button.IsEnabled = $false
    Assert ($button.Template.FindName('Dashes',$button).Visibility -eq 'Visible') 'disabled dashed border'
    $button.ClearValue([Windows.UIElement]::IsEnabledProperty)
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
        Assert ($cards.Items.Count -eq (1 + $bundle.themes.Count)) 'only System Default and the supplied palettes'
        $index = 0
        foreach ($p in $bundle.themes) {
            $index++
            $card = $cards.Items[$index]
            Assert ($card.Content.Id -ceq $p.id) 'catalog order and ID'
            Assert ($card.Content.Name -eq $p.name -and $card.Content.Description -eq $p.description) 'catalog card metadata'
            $cards.SelectedItem = $card
            Idle
            AssertPalette $main $p
            AssertPalette $window $p
            Assert ($card.Template.FindName('Check',$card).Visibility -eq 'Visible') 'selected indicator'
            foreach ($i in 1..5) {
                Assert ($card.FindResource("Swatch$i").Color -eq [Windows.Media.Color]$p.swatches.("s$i")) "preview swatch $i"
            }
            Assert ($main.FindName('GigasPath').Background.Color -eq (RoleColor $p 'inputBackground')) 'input surface'
            Assert ($main.FindName('ScanButton').Background.Color -eq (RoleColor $p 'primaryAction')) 'primary action'
            CheckButtonStates $main.FindName('ScanButton') $p
            Set-WindowsSample ($p.appearance -ne 'dark')
            AssertPalette $main $p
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
    Assert (!$main.TryFindResource('CustomCaption') -and $main.FindResource('DarkFrame') -eq ($p.appearance -ne 'dark')) 'manual mode toggle'
    CheckModal 'Appearance' $openPicker { param($window) $window.Content.FindName('ThemeCards').SelectedIndex = 0 }
    Restart 'system:default'
    foreach ($retired in 'midnight-circuit','family:paper-and-ink','missing-palette') {
        [IO.File]::WriteAllText($PreferenceFile,('"' + $retired + '"'))
        Restart 'system:default'
    }
    [IO.File]::WriteAllText($PreferenceFile,'true')
    Restart 'system:dark'
    [IO.File]::WriteAllText($PreferenceFile,'false')
    Restart 'system:light'
    Write-Output "Passed $($bundle.themes.Count) catalog cards, live switching, role colors and swatches, owned screens, restart, legacy preferences and missing ID fallback"
} finally {
    $main.Close()
    if (!$ExpectedTheme -and (Test-Path -LiteralPath $PreferenceFile)) { Remove-Item -LiteralPath $PreferenceFile }
}
