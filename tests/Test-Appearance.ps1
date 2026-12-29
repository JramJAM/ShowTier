# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Run in 64-bit Windows PowerShell (-STA) after building the executable.
param([string]$VerifySavedMode, [string]$AppearancePath, [string]$AppFolder = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\windows\ShowTier'))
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
$path = Join-Path $AppFolder 'JAM ShowTier.exe'
$assembly = [Reflection.Assembly]::LoadFrom($path)
if ($assembly.GetManifestResourceNames() -like '*.json') { throw 'Unexpected bundled theme data.' }
# Generate disposable themes to exercise the gallery without a bundled catalog.
$roles = @{}
foreach ($key in ('appBackground surface elevatedSurface inputBackground secondaryAction navigationText ' +
    'onPrimaryAction onPrimaryHover onPrimaryPressed selectedForeground').Split()) { $roles[$key] = 's1' }
foreach ($key in ('navigationBackground primaryText secondaryText disabledText controlBorder inputBorder ' +
    'inputText onSecondaryAction selectedBorder focusIndicator successForeground informationForeground ' +
    'warningForeground errorForeground').Split()) { $roles[$key] = 's2' }
foreach ($key in ('alternateSurface decorativeBorder successBackground informationBackground ' +
    'warningBackground errorBackground').Split()) { $roles[$key] = 's3' }
foreach ($key in 'primaryAction primaryHover primaryPressed selectedBackground'.Split()) { $roles[$key] = 's4' }
$catalog = @{ schemaVersion = 2; collectionVersion = '2.0.0'; themes = @(foreach ($i in 1..8) {
    $dark = $i % 2 -eq 0
    $colors = if ($dark) {
        @{s1='#112233';s2='#F2FAFF';s3='#304050';s4='#A0CDFF';s5='#FF9666'}
    } else {
        @{s1='#FBFCFF';s2='#142135';s3='#D7EBFF';s4='#123877';s5='#CA7733'}
    }
    @{schemaVersion=2; id="Sample $i"; name="Fixture $i"; description="Sample palette $i"; roles=$roles
      appearance=@('light','dark')[[int]$dark]; swatches=$colors; treatments=@{hover='underline'}}
}) }
$theme = $assembly.GetType('AnimeOrganizer.SystemAppearance')
$instanceFlags = [Reflection.BindingFlags]'Instance, NonPublic'
$apply = $theme.GetMethod('ApplyWindows', $instanceFlags)
$system = [Windows.UI.ViewManagement.UISettings,Windows.UI.ViewManagement,ContentType=WindowsRuntime]::new()
$app = New-Object Windows.Application
if (!$VerifySavedMode) {
    $work = Join-Path ([IO.Path]::GetTempPath()) ("organizer-appearance-{0}" -f [Guid]::NewGuid())
    $AppearancePath = Join-Path $work 'appearance.json'
    $themePath = Join-Path $work 'themes.local.json'
    $single = Join-Path $work 'single.json'
    $multiple = Join-Path $work 'multiple.json'
    $invalid = Join-Path $work 'invalid.json'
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
    $icon = $button.Content.Child.Children[0]
    $action = if ($dark) { 'Switch to light mode' } else { 'Switch to dark mode' }
    Assert ($main.FindResource('DarkFrame') -eq $dark) 'selected window mode'
    Assert (($main.Background.Color.R -lt $main.Foreground.Color.R) -eq $dark) 'selected window colors'
    Assert ($button.ToolTip -eq $action) 'mode tooltip'
    Assert ($button.Content.Width -eq 19 -and $icon.StrokeThickness -eq 2) 'vector mode icon'
    $figures = [Windows.Media.PathGeometry]::CreateFromGeometry($icon.Data).Figures.Count
    Assert ($figures -eq $(if ($dark) { 9 } else { 1 })) 'sun switches to light and moon switches to dark'
    Assert ([Windows.Automation.AutomationProperties]::GetName($button) -eq $action) 'accessible toggle action'
}

function InvokeGalleryKey([Windows.Input.Key]$name, [int]$expected) {
    $source = [Windows.PresentationSource]::FromVisual($gallery)
    $key = [Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice, $source, 0, $name)
    $key.RoutedEvent = [Windows.Input.Keyboard]::PreviewKeyDownEvent
    $list.RaiseEvent($key)
    Pump
    Assert ($key.Handled -and $list.SelectedIndex -eq $expected) "$name selects item $expected"
}

function CheckGalleryLayout {
    $origin = [Windows.Point]::new(0,0)
    $items = $list.ItemContainerGenerator
    $gallery.Height = 640
    foreach ($columns in 3,2,1) {
        $gallery.Width = @(520,780,1056)[$columns - 1]
        $list.SelectedIndex = 1
        # Normalize text scale for these breakpoints. Selection restores Windows scaling.
        $gallery.Content.LayoutTransform = [Windows.Media.Transform]::Identity
        Pump
        $defaultCard = $items.ContainerFromIndex(0)
        $first = $items.ContainerFromIndex(1)
        $last = $items.ContainerFromIndex($columns)
        $next = $items.ContainerFromIndex($columns + 1)
        $left = $first.TranslatePoint($origin, $list)
        $right = $last.TranslatePoint($origin, $list)
        $below = $next.TranslatePoint($origin, $list)
        Assert ($defaultCard.ActualWidth -ge $list.ActualWidth - 48 -and
            $defaultCard.TranslatePoint($origin,$list).Y -lt $left.Y) 'System Default spans a separate row'
        Assert ([Math]::Abs($left.Y - $right.Y) -lt 2 -and
            $right.X -ge $left.X + ($columns - 1) * $first.ActualWidth - 3 -and
            [Math]::Abs($below.X - $left.X) -lt 2 -and $below.Y -gt $left.Y) "$columns columns"
        $preview = $first.Template.FindName('Preview', $first)
        $center = [Windows.Point]::new($preview.ActualWidth / 2, $preview.ActualHeight / 2)
        Assert ($list.InputHitTest($preview.TranslatePoint($center,$list)) -eq
            $first.Template.FindName('Card', $first)) 'clicking the artwork targets its card'
        InvokeGalleryKey Down ($columns + 1)
        InvokeGalleryKey Up 1
        InvokeGalleryKey Home 0
    }
    $list.SelectedIndex = 1
    InvokeGalleryKey Right 2
    Assert ($first.Template.FindName('Check',$first).Visibility -ne 'Visible') 'previous check hidden'
    InvokeGalleryKey End ($list.Items.Count - 1)
    $end = $items.ContainerFromIndex($list.SelectedIndex)
    Assert ($end.TranslatePoint($origin,$list).Y -lt $list.ActualHeight -and
        $defaultCard.TranslatePoint($origin,$list).Y -lt 0) 'End scrolls to final theme'
    foreach ($width in 1056,520) {
        $gallery.Width = $width
        Pump
        $top = $end.TranslatePoint($origin,$list).Y
        Assert ($top -ge -1 -and $top -lt $list.ActualHeight) 'selected theme remains visible after reflow'
    }
    InvokeGalleryKey Home 0
    Assert ($defaultCard.TranslatePoint($origin,$list).Y -ge -1) 'Home restores top of list'
}

function ClickButton($control) {
    Assert ($control.IsEnabled) "button enabled ($($control.Name))"
    $control.GetType().GetMethod('OnClick', $instanceFlags).Invoke($control, $null)
}

function CheckLicenseTarget {
    $header = $main.FindName('ProductHeader')
    Assert ($main.InputHitTest([Windows.Point]::new(0,0)) -eq $header) 'empty client corner'
    Assert (!$header.Focusable -and !$header.ToolTip -and !$header.Cursor) 'unchanged header behavior'
}

function CheckLicenseDialog {
    $expected = [IO.File]::ReadAllText((Join-Path $AppFolder 'app\LICENSE'))
    $result = @{ Error = $null; Closed = $false }
    [void]$main.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
        $license = $main.OwnedWindows | Where-Object Title -eq 'JAM ShowTier License'
        try {
            Assert ($license.IsVisible -and $license.WindowStartupLocation -eq 'CenterOwner' -and
                $license.ResizeMode -eq 'CanResize' -and $license.MinWidth -eq 380 -and
                $license.MinHeight -eq 300 -and $license.Background.Color -eq $main.Background.Color) 'owned themed license'
            $body = $license.Content
            $text = $body.Children | Where-Object { $_ -is [Windows.Controls.TextBox] }
            Assert ($text.IsReadOnly -and $text.TextWrapping -eq 'Wrap' -and $text.VerticalOffset -eq 0 -and
                $text.VerticalScrollBarVisibility -eq 'Auto' -and $text.ExtentHeight -gt $text.ViewportHeight) 'scrollable from top'
            $text.SelectAll()
            Assert ($text.SelectedText.Replace("`r`n","`n") -ceq $expected) 'complete selectable license'
            $footer = $body.Children | Where-Object { $_ -is [Windows.Controls.DockPanel] }
            Assert ($footer.Children[1].Text.Contains('app/MediaInfo.License.html')) 'third-party notice'
            $close = $footer.Children[0]
            Assert ($close.IsCancel -and $close.Content -eq 'Close') 'Escape and Close'
            ClickButton $close
            $result.Closed = !$license.IsVisible
        } catch { $result.Error = $_ } finally { if ($license.IsVisible) { $license.Close() } }
    })
    $interaction.GetMethod('Show',[Reflection.BindingFlags]'Static, NonPublic').Invoke($null,@($main))
    if ($result.Error) { throw $result.Error }
    Assert $result.Closed 'license dismissed'
}

function CheckManager($action) {
    [void]$main.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
        $manager = $gallery.OwnedWindows | Select-Object -Last 1
        try {
            Assert ($manager.Title -eq 'Add/remove themes') 'manager opened'
            Assert ($manager.Background.Color -eq $main.Background.Color) 'manager follows active appearance'
            $body = $manager.Content
            if ($body -is [Windows.Controls.ScrollViewer]) { $body = $body.Content }
            $custom = $body.FindName('CustomThemes')
            $add = $body.FindName('AddThemes')
            $remove = $body.FindName('RemoveThemes')
            $save = $body.FindName('SaveChanges')
            $changes = $body.FindName('Changes')
            Assert (!$save.IsEnabled -and !$remove.IsEnabled) 'no changes yet'
            Assert ($custom.Items.Count -eq $list.Items.Count - 1) 'System Default excluded'
            if ($action -eq 'Import') {
                Assert ($body.FindName('EmptyList').IsVisible) 'empty library message'
                foreach ($case in 'invalid','valid') {
                    $pickerFiles.Paths = [string[]]@($single, $(if ($case -eq 'invalid') { $invalid } else { $multiple }))
                    ClickButton $add
                    $timer = [Diagnostics.Stopwatch]::StartNew()
                    while (!$add.IsEnabled -and $timer.Elapsed.TotalSeconds -lt 10) { Pump }
                    Assert $add.IsEnabled 'import completed'
                    if ($case -eq 'invalid') {
                        Assert (!$custom.Items.Count -and !$save.IsEnabled -and $changes.Text -like 'No files added*') 'reject invalid batch'
                    } else {
                        Assert ($custom.Items.Count -eq 8 -and $changes.Text -like '*1 duplicate*') "single and collection import ($($changes.Text))"
                    }
                }
            } else {
                if ($action -eq 'Clear') { $custom.SelectAll() }
                else {
                    $custom.SelectedItems.Add($custom.Items[0]) | Out-Null
                    $custom.SelectedItems.Add($custom.Items[1]) | Out-Null
                }
                ClickButton $remove
                Assert (!$remove.IsEnabled -and $save.IsEnabled) 'pending removal'
                if ($action -eq 'Clear') {
                    Assert ($changes.Text -like '*System Default*') 'active theme removal warning'
                }
            }
            if ($action -eq 'Cancel') {
                $lock = [IO.File]::OpenRead($themePath)
                try {
                    [void]$main.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
                        $prompt = $manager.OwnedWindows | Select-Object -Last 1
                        try { Assert ($prompt.Title -eq 'Save themes') 'failed save reported' }
                        catch { $result.Error = $_ } finally { if ($prompt) { $prompt.Close() } }
                    })
                    ClickButton $save
                    Assert ($manager.IsVisible -and $save.IsEnabled) 'failed save allows retry'
                } finally { $lock.Dispose() }
                Assert (([IO.File]::ReadAllText($themePath) | ConvertFrom-Json).themes.Count -eq 8) 'failed save preserves existing library'
                ClickButton $body.FindName('CancelChanges')
            }
            else { ClickButton $save }
            Assert (!$manager.IsVisible) 'manager closed'
        } catch { $result.Error = $_ } finally { if ($manager.IsVisible) { $manager.Close() } }
    })
    ClickButton $manage
    if ($result.Error) { throw $result.Error }
    Pump
}

function CheckManagement($operationName) {
    $result = @{ Error = $null; Opened = $false }
    [void]$main.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
        $gallery = $main.OwnedWindows | Where-Object Title -eq 'Color themes' | Select-Object -First 1
        try {
            $result.Opened = $true
            $list = $gallery.Content.FindName('ThemeList')
            $manage = $gallery.Content.FindName('ManageThemesButton')
            $done = $gallery.Content.FindName('DoneButton')
            $pos = $manage.TranslatePoint([Windows.Point]::new($manage.ActualWidth,0), $done)
            Assert ($pos.X -lt 0 -and [Math]::Abs($pos.Y) -le 3) 'manage and Done share a non-overlapping footer'
            if ($operationName -eq 'Import') {
                Assert ($list.Items.Count -eq 1 -and $list.SelectedIndex -eq 0) 'clean gallery only follows Windows'
                CheckManager 'Import'
                Assert ($list.Items.Count -eq 9 -and $list.SelectedIndex -eq 0) 'gallery refreshed without applying import'
                $data = [IO.File]::ReadAllText($themePath) | ConvertFrom-Json
                Assert ($data.themes[0].treatments.hover -eq 'underline') 'entry metadata preserved'
            } else {
                $list.SelectedIndex = 8
                CheckManager 'Cancel'
                Assert ($list.Items.Count -eq 9 -and $list.SelectedIndex -eq 8) 'cancel preserves themes'
                CheckManager 'Remove'
                Assert ($list.Items.Count -eq 7 -and $list.SelectedIndex -eq 6) 'keep active theme after other removals'
                CheckManager 'Clear'
                Assert ($list.Items.Count -eq 1 -and $list.SelectedIndex -eq 0 -and !$follow.IsEnabled) 'active removal restores System Default'
                Assert (([IO.File]::ReadAllText($themePath) | ConvertFrom-Json).themes.Count -eq 0) 'empty library saved'
                Assert (([IO.File]::ReadAllText($multiple) | ConvertFrom-Json).themes.Count -eq 8) 'source unchanged'
            }
        } catch { $result.Error = $_ } finally { if ($gallery.IsVisible) { $gallery.Close() } }
    })
    ClickButton $palette
    if ($result.Error) { throw $result.Error }
    Assert $result.Opened 'gallery opened for theme management'
    Write-Output "Passed theme management $operationName"
}

function CheckGallery([bool]$restore, [int]$toggleIndex = -1) {
    $result = @{ Error = $null; Opened = $false }
    [void]$main.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
        $gallery = $main.OwnedWindows | Where-Object Title -eq 'Color themes' | Select-Object -First 1
        try {
            $result.Opened = $true
            $list = $gallery.Content.FindName('ThemeList')
            Assert ($list.Items.Count -eq ($catalog.themes.Count + 1)) 'all themes loaded'
            Assert ($list.Items[0].Name -ceq 'System Default') 'System Default first'
            if ($toggleIndex -ge 0) {
                $list.SelectedIndex = $toggleIndex + 1
                $gallery.UpdateLayout()
                AssertMode ($catalog.themes[$toggleIndex].appearance -eq 'dark')
                if ($catalog.themes[$toggleIndex].appearance -eq 'dark') {
                    $source = [Windows.PresentationSource]::FromVisual($gallery)
                    $key = [Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,$source,0,[Windows.Input.Key]::Escape)
                    $key.RoutedEvent = [Windows.Input.Keyboard]::PreviewKeyDownEvent
                    $list.RaiseEvent($key)
                    Assert $key.Handled 'Escape handled'
                } else {
                    $done = $gallery.Content.FindName('DoneButton')
                    $done.GetType().GetMethod('OnClick', $instanceFlags).Invoke($done, $null)
                }
                Assert (!$gallery.IsVisible) 'picker closed'
                return
            }
            if ($restore) {
                Assert ($list.SelectedItem.Id -ceq $catalog.themes[-1].id) 'gallery reopens at current theme'
                $list.SelectedIndex = 0
                Assert (!$follow.IsEnabled) 'System Default clears overrides'
                return
            }
            Assert ($list.SelectedIndex -eq 0) 'initial selection'
            CheckGalleryLayout
            for ($i = 0; $i -lt $catalog.themes.Count; $i++) {
                $entry = $catalog.themes[$i]
                $card = $list.ItemContainerGenerator.ContainerFromIndex($i + 1)
                $preview = $card.Template.FindName('Preview', $card)
                Assert ($preview.IsVisible -and $preview.Background.Color -eq [Windows.Media.Color]$entry.swatches.($entry.roles.appBackground)) "unselected preview $i"
                Assert ([Windows.Automation.AutomationProperties]::GetName($card).Contains($entry.name)) "accessible theme name $i"
                Assert ([Windows.Automation.AutomationProperties]::GetItemStatus($card) -eq $entry.appearance) "accessible mode $i"
                Assert ($card.Template.FindName('Mode', $card).Text -eq $entry.appearance) "appearance badge $i"
                $list.SelectedIndex = $i + 1
                $item = $list.SelectedItem
                $list.ScrollIntoView($item)
                $gallery.UpdateLayout()
                AssertMode ($entry.appearance -eq 'dark')
                Assert ($button.IsEnabled) 'mode button available with custom theme'
                Assert ($item.Id -ceq $entry.id -and $item.Name -ceq $entry.name) "theme order $i"
                Assert ($preview.Background.Color -eq $main.Background.Color) "selected preview $i"
                Assert ($card.Template.FindName('Check', $card).Visibility -eq 'Visible') "selected indicator $i"
                Assert ($card.Template.FindName('Colors', $card).Items.Count -eq 5) 'five visible swatches'
                for ($j=0; $j -lt 5; $j++) {
                    Assert ($item.Swatches[$j].Color -eq [Windows.Media.Color]$entry.swatches.('s'+($j+1))) 'swatch color'
                }
                Assert ($main.Background.Color -eq [Windows.Media.Color]$entry.swatches.($entry.roles.appBackground)) 'live surface'
                Assert ($main.FindResource('ScanAlternateRow').Color -eq [Windows.Media.Color]$entry.swatches.($entry.roles.alternateSurface)) 'live alternate scan row'
                Assert ($main.FindResource('Selection').Color -eq [Windows.Media.Color]$entry.swatches.($entry.roles.primaryAction)) 'live action'
                Assert ($gallery.Background.Color -eq $main.Background.Color -and $dialog.Background.Color -eq $main.Background.Color) 'live dialogs'
                Assert (([IO.File]::ReadAllText($AppearancePath) | ConvertFrom-Json) -ceq ('custom:' + $entry.id)) 'saved ID'
            }
            $apply.Invoke($appearance,@([Windows.Media.Colors]::White,[Windows.Media.Colors]::Black,
                [Windows.Media.Colors]::Blue,[Windows.Media.Colors]::Blue,[Windows.Media.Colors]::Blue,$true,1.5,$false,$false))
            $gallery.UpdateLayout()
            Assert ($gallery.Content.LayoutTransform.ScaleX -eq 1.5) 'gallery scaling'
            Assert (!$preview.IsVisible -and !$card.Template.FindName('Colors', $card).IsVisible) 'contrast hides previews and swatches'
            Assert ($gallery.Background.Color -eq [Windows.SystemColors]::WindowColor -and $button.IsEnabled) 'high contrast overrides custom theme without disabling the button'
            Assert ($gallery.FindResource('SwatchVisibility') -eq 'Collapsed') 'contrast suppresses custom colors'
            $theme.GetMethod('ReadWindows',$instanceFlags).Invoke($appearance,$null)
            Assert ($main.Background.Color -eq [Windows.Media.Color]$entry.swatches.($entry.roles.appBackground)) 'custom theme resumed'
            Assert ($list.SelectedItem.Id -ceq $entry.id) 'selection survives contrast changes'
        } catch { $result.Error = $_ } finally { if ($gallery -and $gallery.IsVisible) { $gallery.Close() } }
    })
    $palette.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($result.Error) { throw $result.Error }
    Assert $result.Opened 'gallery opened'
    Assert ($palette.IsFocused) 'palette regains logical focus'
}

if ($VerifySavedMode) {
    try {
        $main.Show()
        Pump
        if ($VerifySavedMode -eq 'Custom') {
            $last = $catalog.themes[-1]
            Assert $follow.IsEnabled 'custom theme restored'
            Assert ($main.Background.Color -eq [Windows.Media.Color]$last.swatches.($last.roles.appBackground)) 'saved theme color'
        } elseif ($VerifySavedMode -eq 'Windows') {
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
    $interaction = $assembly.GetType('AnimeOrganizer.LicenseInteraction')
    $initialWidth = $main.Width
    $main.Width = $main.MinWidth
    Pump
    CheckLicenseTarget
    $main.Width = $initialWidth
    Pump
    CheckLicenseDialog
    $palette = $main.FindName('ThemesButton')
    Assert ($palette -and [Windows.Automation.AutomationProperties]::GetName($palette) -eq 'Color themes') 'accessible palette button'
    $position = $palette.TranslatePoint([Windows.Point]::new($palette.ActualWidth,0), $button)
    Assert ($position.X -lt 0 -and $position.X -gt -14 -and $position.Y -eq 0) 'palette immediately left of appearance toggle'
    $parse = $assembly.GetType('AnimeOrganizer.ColorTheme').GetMethod('Parse', [Reflection.BindingFlags]'Static,NonPublic')
    function AssertInvalid([string]$json) {
        try { [void]$parse.Invoke($null,@($json)) }
        catch { if ($_.Exception.InnerException -is [IO.InvalidDataException]) { return }; throw }
        throw 'Invalid theme was accepted.'
    }
    AssertInvalid '{'
    $fixture = $catalog | ConvertTo-Json -Depth 8 | ConvertFrom-Json
    $fixture.themes = @($fixture.themes[0])
    $fixture.themes[0].id = 'sample-theme'
    Assert ($parse.Invoke($null,@([string]($fixture | ConvertTo-Json -Depth 8)))[0].Id -eq 'sample-theme') 'new theme ID recognized'
    $fixture.themes[0].roles.primaryText = 'missing'
    AssertInvalid ($fixture | ConvertTo-Json -Depth 8)
    $fixture.themes[0].roles.primaryText = 's2'
    $fixture.themes[0].id = 'system:default'
    AssertInvalid ($fixture | ConvertTo-Json -Depth 8)
    [void][IO.Directory]::CreateDirectory($work)
    [IO.File]::WriteAllText($single, ($catalog.themes[0] | ConvertTo-Json -Depth 8))
    [IO.File]::WriteAllText($multiple, ($catalog | ConvertTo-Json -Depth 8))
    [IO.File]::WriteAllText($invalid, '{')
    $pickerFiles = @{ Paths = $null }
    $controller.GetType().GetField('PickThemeFiles',$instanceFlags).SetValue($controller,
        ([Func[Windows.Window,string[]]]{ param($owner) return ,$pickerFiles.Paths }))
    $review = $assembly.GetType('AnimeOrganizer.ReviewWindows')
    $table = $review.GetMethod('Table').Invoke($null, @('Comparison'))
    $dialog = $review.GetMethod('Dialog').Invoke($null, @($main, 'Comparison', $table, 800, 500))
    $dialog.WindowStartupLocation = 'Manual'
    $dialog.Left = -16000
    $dialog.ShowActivated = $false
    $dialog.Show()
    if (!$main.FindName('LocationsCard').IsVisible) { ClickButton $main.FindName('ExpandSidebar'); Pump }
    $grid = $main.FindName('ResultGrid')
    $row = [Activator]::CreateInstance($assembly.GetType('AnimeOrganizer.Row'), $true)
    $row.Show = 'Test duplicate'
    $row.HasDuplicateFolder = $true
    $empty = [Activator]::CreateInstance($row.GetType(), $true)
    $empty.Show = 'Empty duplicate'
    $empty.IsEmptyFolder = $empty.HasDuplicateFolder = $true
    $ordinary = foreach ($index in 1..3) {
        $sample = [Activator]::CreateInstance($row.GetType(), $true)
        $sample.Show = "Ordinary $index"
        $sample
    }
    $grid.ItemsSource = @($row, $empty) + $ordinary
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
        CheckLicenseTarget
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
        $base = $grid.ItemContainerGenerator.ContainerFromIndex(2).Background.Color
        $alternate = $grid.ItemContainerGenerator.ContainerFromIndex(3).Background.Color
        Assert ($base -eq $resources['Surface'].Color -and $grid.ItemContainerGenerator.ContainerFromIndex(4).Background.Color -eq $base) "$name repeating base rows"
        Assert ($alternate -eq $resources['ScanAlternateRow'].Color) "$name alternating scan row"
        if ($contrast) {
            Assert ($alternate -eq $base) 'Use native high contrast backgrounds'
        } else {
            Assert ([Math]::Abs([int]$base.R - $alternate.R) -ge 12) "$name visible scan row contrast"
        }
        $menu = $duplicate.ContextMenu
        Assert ($menu.Background.Color -eq $resources['PopupSurface'].Color) "$name row context menu"
        $picker = $main.FindName('ModePicker')
        $picker.IsDropDownOpen = $true
        Pump
        Assert ($picker.ItemContainerGenerator.ContainerFromIndex(0).Foreground.Color -eq $resources['Text'].Color -or
            $picker.ItemContainerGenerator.ContainerFromIndex(0).Foreground.Color -eq $resources['SelectionText'].Color) "$name dropdown"
        $picker.IsDropDownOpen = $false
        if ($contrast) {
            Assert ($button.IsEnabled -and $button.ToolTip -eq 'Use system default') 'contrast allows restoring System Default'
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
    CheckModal 'Move history' { $main.FindName('ExpandHistoryButton').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent)) }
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
        $corner = $button.TranslatePoint([Windows.Point]::new($button.ActualWidth, 0), $body)
        $rightInset = $body.ActualWidth - $corner.X
        Assert ($rightInset -ge 0 -and $rightInset -le 60 -and
            $corner.Y -ge 0 -and $corner.Y -lt 30) 'appearance controls at top right of app header'
        foreach ($click in 1..2) {
            $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            [void][AppearanceNotification]::SendMessage($hwnd, 0x1a, [IntPtr]::Zero, [IntPtr]::Zero)
            Pump
            $dark = !$dark
            AssertMode $dark
            Assert ($dialog.Background.Color -eq $main.Background.Color) 'open dialog follows toggle'
            Assert ($main.FindResource('Selection').Color -eq $nativeAccent) 'toggle keeps Windows accent'
            $mode = if ($dark) { 'Dark' } else { 'Light' }
            if ($click -eq 1) { CheckRestart $mode } else { CheckRestart 'Windows' }
            Write-Output "Passed $mode mode toggle and restart"
        }
        $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
        Assert $follow.IsEnabled 'can return to Windows mode'
        $follow.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
        Pump
        AssertMode $dark
        CheckRestart 'Windows'
        CheckManagement "Import"
        CheckGallery $false
        Write-Output 'Passed theme previews, selection, responsive layout, scrolling, keyboard and contrast checks'
        CheckRestart 'Custom'
        CheckGallery $true
        CheckRestart 'Windows'
        foreach ($mode in 'light','dark') {
            $index = [array]::IndexOf($catalog.themes.appearance, $mode)
            Assert ($index -ge 0) "fixture for $mode"
            CheckGallery $false $index
            AssertMode ($mode -eq 'dark')
            $targetDark = $mode -eq 'light'
            $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            Pump
            AssertMode $targetDark
            Assert ($main.FindResource('Selection').Color -eq $nativeAccent) 'custom theme replaced by Windows colors'
            Assert ($follow.IsEnabled -eq ($targetDark -ne $dark)) 'follow desktop when target matches Windows'
            if ($targetDark -eq $dark) { CheckRestart 'Windows' }
            elseif ($targetDark) { CheckRestart 'Dark' }
            else { CheckRestart 'Light' }
        }
        CheckManagement "Remove"
        CheckRestart 'Windows'
        [IO.File]::WriteAllText($AppearancePath, '"custom:missing"')
        CheckRestart 'Windows'
        [IO.File]::WriteAllText($themePath, '{')
        CheckRestart 'Windows'
        Assert ([IO.File]::ReadAllText($themePath) -eq '{') 'unreadable library preserved'
        [IO.File]::WriteAllText($AppearancePath, 'true')
        CheckRestart 'Dark'
        [IO.File]::WriteAllText($AppearancePath, 'false')
        CheckRestart 'Light'
        Write-Output 'Passed Follow Windows, retired selection fallback and legacy light/dark preferences'
    }
} finally {
    if ($dialog) { $dialog.Close() }
    $main.Close()
    if ((Split-Path -Parent $work) -ne [IO.Path]::GetTempPath().TrimEnd([char]92) -or
        (Split-Path -Leaf $work) -notlike 'organizer-appearance-*') { throw 'Unexpected test directory.' }
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
    if (Test-Path -LiteralPath $work) { throw 'Appearance test directory remains.' }
}
