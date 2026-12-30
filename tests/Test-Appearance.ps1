# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Run in 64-bit Windows PowerShell (-STA) after building the executable.
param([string]$VerifySavedMode, [string]$AppearancePath, [string]$AppFolder = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\windows\ShowTier'),
    [switch]$Isolated)
$ErrorActionPreference = 'Stop'
# The manager now edits the file beside the executable. Run against a disposable
# installation in a child process so the executable is unlocked before cleanup.
$fixturePath = Join-Path (Split-Path -Parent $PSScriptRoot) 'assets\JAM Themes.json'
if (!$Isolated -and !$VerifySavedMode) {
    $sandbox = Join-Path ([IO.Path]::GetTempPath()) ("organizer-install-{0}" -f [Guid]::NewGuid())
    if (Test-Path -LiteralPath $sandbox) { throw 'Test installation already exists.' }
    try {
        [void][IO.Directory]::CreateDirectory((Join-Path $sandbox 'app\assets'))
        foreach ($file in 'JAM ShowTier.exe','app\LICENSE') {
            [IO.File]::Copy((Join-Path $AppFolder $file), (Join-Path $sandbox $file))
        }
        [IO.File]::Copy($fixturePath, (Join-Path $sandbox 'app\assets\JAM Themes.json'))
        & powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -STA -File $PSCommandPath -AppFolder $sandbox -Isolated
        if ($LASTEXITCODE -ne 0) { throw 'Isolated appearance tests failed.' }
    } finally {
        if (Test-Path -LiteralPath $sandbox) { Remove-Item -LiteralPath $sandbox -Recurse -Force }
        if (Test-Path -LiteralPath $sandbox) { throw 'Test installation remains.' }
    }
    return
}
if ((Split-Path -Parent $AppFolder) -ne [IO.Path]::GetTempPath().TrimEnd([char]92) -or
    (Split-Path -Leaf $AppFolder) -notmatch '^organizer-install-[a-f0-9-]{36}$') { throw 'Expected an isolated test installation.' }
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
$catalogPath = Join-Path $AppFolder 'app\assets\JAM Themes.json'
$catalog = [IO.File]::ReadAllText($fixturePath) | ConvertFrom-Json
if ($catalog.themes.Count -ne 26) { throw 'Expected all thirteen bundled pairs.' }
$theme = $assembly.GetType('AnimeOrganizer.SystemAppearance')
$instanceFlags = [Reflection.BindingFlags]'Instance, NonPublic'
$apply = $theme.GetMethod('ApplyWindows', $instanceFlags)
$system = [Windows.UI.ViewManagement.UISettings,Windows.UI.ViewManagement,ContentType=WindowsRuntime]::new()
$app = New-Object Windows.Application
$work = Join-Path ([IO.Path]::GetTempPath()) ("organizer-appearance-{0}" -f [Guid]::NewGuid())
if (Test-Path -LiteralPath $work) { throw 'Test directory already exists.' }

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

function CheckRestart($mode) {
    & powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -STA -File $PSCommandPath -VerifySavedMode $mode -AppearancePath $AppearancePath -AppFolder $AppFolder
    Assert ($LASTEXITCODE -eq 0) "fresh process restored $mode mode"
}
function AssertMode([bool]$dark) {
    $icon = $button.Content.Child.Children[0]
    $mode = if ($dark) { 'Dark' } else { 'Light' }
    Assert ($main.FindResource('DarkFrame') -eq $dark) 'selected window mode'
    Assert (($main.Background.Color.R -lt $main.Foreground.Color.R) -eq $dark) 'selected window colors'
    Assert ($button.ToolTip -like "App appearance: $mode (*)*Right-click or Shift-click*") 'mode tooltip'
    Assert ($button.Content.Width -eq 19 -and $icon.StrokeThickness -eq 2) 'vector mode icon'
    $figures = [Windows.Media.PathGeometry]::CreateFromGeometry($icon.Data).Figures.Count
    Assert ($figures -eq $(if ($dark) { 1 } else { 9 })) 'sun indicates light and moon indicates dark'
    Assert ([Windows.Automation.AutomationProperties]::GetName($button) -like "App appearance: $mode (*)") 'accessible toggle state'
    Assert ([Windows.Automation.AutomationProperties]::GetHelpText($button) -like '*restore System Default*') 'accessible reset'
}

function InvokeKey($control, [Windows.Input.Key]$name) {
    $source = [Windows.PresentationSource]::FromVisual($control)
    $key = [Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice, $source, 0, $name)
    $key.RoutedEvent = [Windows.Input.Keyboard]::PreviewKeyDownEvent
    $control.RaiseEvent($key)
    Assert $key.Handled "$name handled"
    Pump
}

function GetHitButton($element) {
    $center = [Windows.Point]::new($element.ActualWidth / 2, $element.ActualHeight / 2)
    $hit = $gallery.InputHitTest($element.TranslatePoint($center, $gallery))
    while ($hit -and $hit -isnot [Windows.Controls.Primitives.ButtonBase]) {
        $hit = [Windows.Media.VisualTreeHelper]::GetParent($hit)
    }
    return $hit
}

function CheckGalleryLayout {
    $gallery.Height = 620
    foreach ($columns in 3,2,1) {
        $gallery.Width = @(380,745,1056)[$columns - 1]
        $gallery.Content.LayoutTransform = [Windows.Media.Transform]::Identity
        Pump
        Assert ($choices.ColumnDefinitions.Count -eq $columns) "$columns columns"
        Assert ([Windows.Controls.Grid]::GetColumnSpan($cards[0]) -eq $columns) 'System Default spans first row'
        $switch = $cards[1].FindName('Switch')
        Assert ((GetHitButton $cards[1].FindName('Preview')) -eq $cards[1].FindName('Option') -and
            (GetHitButton $switch) -eq $switch) 'preview and apply have independent hit targets'
        InvokeKey $cards[0].FindName('Option') Down
        Assert $cards[1].FindName('Option').IsChecked 'Down selects first card'
        InvokeKey $cards[1].FindName('Option') Down
        Assert $cards[$columns + 1].FindName('Option').IsChecked 'Down selects next row'
        InvokeKey $cards[$columns + 1].FindName('Option') Up
        Assert $cards[1].FindName('Option').IsChecked 'Up returns to previous row'
        InvokeKey $cards[1].FindName('Option') Right
        Assert $cards[2].FindName('Option').IsChecked 'Right selects next card'
        InvokeKey $cards[2].FindName('Option') Left
        InvokeKey $cards[1].FindName('Option') End
        Assert ($cards[$cards.Count-1].FindName('Option').IsChecked -and $viewport.VerticalOffset -gt 0) 'End scrolls to last card'
        InvokeKey $cards[$cards.Count-1].FindName('Option') Home
        Assert ($cards[0].FindName('Option').IsChecked -and $viewport.VerticalOffset -lt 10) 'Home restores System Default'
    }
    $gallery.Width = 1056
    Pump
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

function CheckExport($path, $count) {
    $json = [IO.File]::ReadAllText($path)
    $doc = $json | ConvertFrom-Json
    Assert ($doc.themes.Count -eq $count -and $doc.Source -ceq 'https://github.com/JramJAM' -and
        [regex]::Matches($json, '"Source"\s*:').Count -eq 1) "export $count themes"
}

function CheckManager([bool]$remove) {
    [void]$main.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
        $manager = $gallery.OwnedWindows | Select-Object -Last 1
        try {
            Assert ($manager.Title -eq 'Add/remove themes') 'manager opened'
            Assert ($manager.Background.Color -eq $main.Background.Color) 'manager follows active appearance'
            $body = $manager.Content
            if ($body -is [Windows.Controls.ScrollViewer]) { $body = $body.Content }
            $rows = $body.FindName('Rows').Children
            $add = $body.FindName('Add')
            $changes = $body.FindName('Status')
            if (!$remove) {
                Assert ($rows.Count -eq 26) 'manager lists both variants and excludes System Default'
                foreach ($case in @(@($invalid,26,'Could not add*'),@($catalogPath,26,'Skipped 26*'),@($single,27,'Added 1*'),
                    @($multiple,28,'Added 1*Skipped 1*'),@($multiple,28,'Skipped 2*'))) {
                    $testChooser.Path = $case[0]
                    ClickButton $add
                    $timer = [Diagnostics.Stopwatch]::StartNew()
                    while (!$add.IsEnabled -and $timer.Elapsed.TotalSeconds -lt 10) { Pump }
                    Assert ($add.IsEnabled -and $rows.Count -eq $case[1] -and $changes.Text -like $case[2]) "import result $($changes.Text)"
                    if ($case[1] -eq 26) { Assert (!(Test-Path -LiteralPath $themePath)) 'no personal file before successful import' }
                }
                CheckExport $themePath 2
                Assert ([IO.File]::ReadAllText($catalogPath) -ceq [IO.File]::ReadAllText($fixturePath)) 'imports leave defaults untouched'
                $testChooser.Export = Join-Path $work 'export.json'
                ClickButton $body.FindName('ExportAll')
                CheckExport $testChooser.Export 28
                $saved = [IO.File]::ReadAllText($testChooser.Export)
                Assert ((($saved | ConvertFrom-Json).themes | Where-Object id -eq 'sample-palette').extension -ceq 'preserve') 'theme metadata round trip'
                ClickButton $body.FindName('ExportAll')
                Assert ($changes.Text -like 'Could not export*' -and [IO.File]::ReadAllText($testChooser.Export) -ceq $saved) 'existing export preserved'
                $paired = $rows | Where-Object { $_.DataContext.Id -like "*$($catalog.themes[0].id)*" }
                $sample = $rows | Where-Object { $_.DataContext.Id -like '*sample-palette*' }
                $menu = $paired.FindName('Export').ContextMenu
                Assert ($menu.Items.Count -eq 3 -and !$sample.FindName('Export').ContextMenu) 'export actions match links'
                foreach ($index in 0,1,2) {
                    $testChooser.Export = Join-Path $work "variant-$index.json"
                    if ($index -eq 2) {
                        $testChooser.Export = Join-Path $work 'split'
                        [void][IO.Directory]::CreateDirectory($testChooser.Export)
                    }
                    $menu.Items[$index].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
                    if ($index -lt 2) { CheckExport $testChooser.Export ($index + 1) }
                    else {
                        $files = @(Get-ChildItem -LiteralPath $testChooser.Export -Filter '*.json')
                        Assert ($files.Count -eq 2) 'split export writes two files'
                        foreach ($file in $files) { CheckExport $file.FullName 1 }
                    }
                }
            } else {
                Assert ($rows.Count -eq 28) 'imports retained'
                $sample = $rows | Where-Object { $_.DataContext.Id -like '*sample-palette*' }
                ClickButton $sample.FindName('Request')
                Assert ($body.FindName('Prompt').Text -like '*System Default*' -and !$add.IsEnabled) 'removing active theme warns'
                InvokeKey $body.FindName('Cancel') Escape
                Assert ($rows.Count -eq 28 -and $add.IsEnabled -and $follow.IsEnabled) 'Escape cancels removal'
                $lock = [IO.File]::OpenRead($themePath)
                try {
                    ClickButton $sample.FindName('Request')
                    ClickButton $body.FindName('Remove')
                    Assert ($rows.Count -eq 28 -and $changes.Text -like 'Could not remove*') 'failed save preserves library'
                } finally { $lock.Dispose() }
                foreach ($id in 'sample-palette',$catalog.themes[0].id) {
                    $row = $rows | Where-Object { $_.DataContext.Id -like "*$id*" }
                    ClickButton $row.FindName('Request')
                    ClickButton $body.FindName('Remove')
                }
                CheckExport $themePath 1
                CheckExport $catalogPath 25
                Assert ($rows.Count -eq 26 -and !$follow.IsEnabled) 'active removal restores System Default'
            }
            InvokeKey $add Escape
            Assert (!$manager.IsVisible) 'Escape closes manager'
        } catch { $result.Error = $_ } finally { if ($manager.IsVisible) { $manager.Close() } }
    })
    ClickButton $gallery.Content.FindName('Manage')
    if ($result.Error) { throw $result.Error }
    Pump
}

function CheckGallery($action) {
    $result = @{ Error = $null; Opened = $false }
    [void]$main.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
        $gallery = $main.OwnedWindows | Where-Object Title -eq 'Color themes' | Select-Object -First 1
        try {
            $result.Opened = $true
            $choices = $gallery.Content.FindName('Choices')
            $cards = $choices.Children
            $viewport = $gallery.Content.FindName('Viewport')
            $selection = $gallery.Content.FindName('Selection')
            Assert ($cards[0].DataContext.Name -ceq 'System Default') 'System Default comes first'
            if ($action -eq 'Initial') {
                Assert ($cards.Count -eq 14 -and $cards[0].FindName('Option').IsChecked) 'thirteen canonical pairs replace the legacy library'
                $names = @($cards | Select-Object -Skip 1 | ForEach-Object { $_.DataContext.Name })
                Assert (($names -join ',') -ceq (($catalog.themes.name | Sort-Object -Unique) -join ',')) 'alphabetical pairs'
                CheckGalleryLayout
                $sky = $cards | Where-Object { $_.DataContext.Name -eq 'Sky' }
                $switch = $sky.FindName('Switch')
                $before = $main.Background.Color
                $sample = $sky.FindName('Preview').Content.Children[0].Child
                Assert ($sample.Children[0].Child.Children[2].Text -ceq 'JAM ShowTier' -and
                    $sample.Children[4].Background.Color -eq $sample.DataContext['OptionSelection'].Color) 'organizer in candidate colors'
                $sampleColor = $sample.Background.Color
                $initial = $sky.DataContext.Mode
                ClickButton $switch
                Pump
                Assert ($sky.FindName('Preview').Content.Children[0].Child.Background.Color -ne $sampleColor) 'preview recolors organizer'
                Assert ($sky.DataContext.Mode -ne $initial -and $before -eq $main.Background.Color -and
                    !$follow.IsEnabled -and $cards[0].FindName('Option').IsChecked) 'paired preview never applies'
                Assert ([Windows.Automation.AutomationProperties]::GetName($switch) -like "Preview Sky ($initial)*") 'accessible preview target'
                CheckManager $false
                Assert ($cards.Count -eq 16) 'added themes appear immediately'
                $sky = $cards | Where-Object { $_.DataContext.Name -eq 'Sky' }
                Assert ($sky.DataContext.Mode -ne $initial) 'manual preview survives imports'
                if ($sky.DataContext.Mode -eq 'Light') { ClickButton $sky.FindName('Switch') }
                InvokeKey $sky.FindName('Option') Enter
                Assert ($selection.Text -ceq 'Sky (Dark) selected.') 'Enter applies displayed variant'
                AssertMode $true
                $entry = $catalog.themes | Where-Object { $_.name -ceq 'Sky' -and $_.appearance -ceq 'dark' }
                Assert ($main.Background.Color -eq [Windows.Media.Color]$entry.swatches.($entry.roles.appBackground)) 'live theme surface'
                Assert ($main.FindResource('Selection').Color -eq [Windows.Media.Color]$entry.swatches.($entry.roles.primaryAction)) 'live theme actions'
                Assert ($gallery.Background.Color -eq $main.Background.Color -and $dialog.Background.Color -eq $main.Background.Color) 'live dialogs'
                $owner = $main.Content
                if ($owner -is [Windows.Controls.ScrollViewer]) { $owner = $owner.Content }
                $dimming = $owner.Children | Where-Object { $_ -is [Windows.Controls.Border] -and !$_.IsHitTestVisible -and
                    $_.Opacity -eq $entry.scrimOpacity -and $_.Background.Color -eq [Windows.Media.Color]$entry.swatches.($entry.roles.modalScrim) }
                Assert ($null -ne $dimming) 'modal dimming follows the selected theme'
                Assert (([IO.File]::ReadAllText($preference) | ConvertFrom-Json) -ceq ('theme:' + $entry.id)) 'saved ID'
                foreach ($card in $cards) {
                    if ($card.FindName('Switch').IsVisible) { Assert ($card.DataContext.Mode -ceq 'Dark') 'paired cards follow active mode' }
                }
                $preview = $sky.FindName('Preview')
                Assert ($preview.IsVisible -and $preview.Content.Children[1].Children.Count -eq 5) 'sample and swatches'
                $apply.Invoke($appearance,@([Windows.Media.Colors]::White,[Windows.Media.Colors]::Black,
                    [Windows.Media.Colors]::Blue,[Windows.Media.Colors]::Blue,[Windows.Media.Colors]::Blue,$true,1.5,$false,$false))
                $gallery.UpdateLayout()
                Assert ($gallery.Content.LayoutTransform.ScaleX -eq 1.5) 'gallery scaling'
                Assert (!$preview.IsVisible -and $gallery.Background.Color -eq [Windows.SystemColors]::WindowColor) 'contrast takes precedence'
                $theme.GetMethod('ReadWindows',$instanceFlags).Invoke($appearance,$null)
                Assert ($sky.FindName('Option').IsChecked -and $preview.IsVisible) 'selected variant restored after contrast'
                ClickButton $sky.FindName('Switch')
                Assert (!$sky.FindName('Option').IsChecked -and $selection.Text -ceq 'Sky (Dark) selected.') 'unapplied preview hides check'
                InvokeKey $sky.FindName('Switch') Escape
            } elseif ($action -eq 'Unlinked') {
                $flat = $cards | Where-Object { $_.DataContext.Name -eq 'All one color' }
                ClickButton $flat.FindName('Option')
                Assert ($main.Background.Color -ne $main.Foreground.Color) 'low-contrast palette keeps text readable'
                $item = $cards | Where-Object { $_.DataContext.Name -eq 'Unlinked sample' }
                Assert (!$item.FindName('Switch').IsVisible -and $item.DataContext.BadgeVisibility -eq 'Visible') 'unlinked mode badge'
                ClickButton $item.FindName('Option')
                Assert ($selection.Text -ceq 'Unlinked sample selected.') 'unlinked selection label'
                ClickButton $gallery.Content.FindName('Done')
            } elseif ($action -eq 'PersonalOnly') {
                $item = $cards | Where-Object { $_.DataContext.Name -eq 'Unlinked sample' }
                Assert ($cards.Count -eq 3 -and $item.FindName('Option').IsChecked -and
                    !(Test-Path -LiteralPath $catalogPath)) 'reopen keeps personal selection without recreating defaults'
                ClickButton $gallery.Content.FindName('Done')
            } else {
                CheckManager $true
                Assert ($cards.Count -eq 15 -and $cards[0].FindName('Option').IsChecked) 'removed default leaves its partner'
                ClickButton $gallery.Content.FindName('Done')
            }
            Assert (!$gallery.IsVisible) 'gallery closed'
        } catch { $result.Error = $_ } finally { if ($gallery -and $gallery.IsVisible) { $gallery.Close() } }
    })
    ClickButton $palette
    if ($result.Error) { throw $result.Error }
    Assert ($result.Opened -and $palette.IsFocused) 'palette opens and regains focus'
}

try {
    if (!$VerifySavedMode) {
        [void][IO.Directory]::CreateDirectory($work)
        $AppearancePath = Join-Path $work 'appearance.json'
        $preference = Join-Path $work 'appearance-v1.local.json'
        $themePath = Join-Path $work 'User Themes.json'
        $combined = Join-Path $work 'color-themes-v1.local.json'
        $legacy = Join-Path $work 'themes.local.json'
        $single = Join-Path $work 'single.json'
        $multiple = Join-Path $work 'multiple.json'
        $invalid = Join-Path $work 'invalid.json'
        $fixture = [IO.File]::ReadAllText($catalogPath) | ConvertFrom-Json
        $first = $fixture.themes[0]
        $first.PSObject.Properties.Remove('pairedThemeId')
        $first.id = 'sample-palette'
        $first.name = 'Unlinked sample'
        $first | Add-Member -NotePropertyName extension -NotePropertyValue 'preserve'
        $other = $fixture.themes[1]
        $other.PSObject.Properties.Remove('pairedThemeId')
        $other.id = 'sample-monochrome'
        $other.name = 'All one color'
        foreach ($key in 's1','s2','s3','s4','s5') { $other.swatches.$key = '#747474' }
        [IO.File]::WriteAllText($single, ($first | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($multiple, (@{themes=@($first,$other)} | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($invalid, '{')
        $legacyContent = @{ schemaVersion=2; themes=@($first) } | ConvertTo-Json -Depth 8
        [IO.File]::WriteAllText($legacy, $legacyContent)
        [IO.File]::WriteAllText($combined, $legacyContent)
        [IO.File]::WriteAllText($AppearancePath, '"custom:sample-palette"')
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

    $button = $main.FindName('AppearanceButton')
    $follow = $button.ContextMenu.Items[0]

    if ($VerifySavedMode) {
        try {
            $main.Show()
            Pump
            if ($VerifySavedMode -eq 'Custom') {
                Assert ($follow.IsEnabled -and $button.ToolTip -like '*Dark (Sky)*') 'paired theme restored'
            } elseif ($VerifySavedMode -eq 'Edited') {
                $library = $theme.GetField('library',$instanceFlags).GetValue($appearance)
                $items = $library.GetType().GetProperty('Themes',$instanceFlags).GetValue($library)
                Assert ($items.Count -eq 26 -and $items.Id -contains 'sample-monochrome' -and
                    $items.Id -notcontains 'sample-palette' -and $items.Id -notcontains $catalog.themes[0].id -and
                    !$follow.IsEnabled) 'second launch preserves edits and removals'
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
    $position = $button.TranslatePoint([Windows.Point]::new($button.ActualWidth,0), $palette)
    Assert ($position.X -lt 0 -and $position.X -gt -14 -and $position.Y -eq 0) 'palette immediately right of appearance toggle'
    $testChooser = @{ Path = $null; Export = $null }
    $controller.GetType().GetField('PickThemeFile',$instanceFlags).SetValue($controller,
        ([Func[Windows.Window,string]]{ param($owner) return $testChooser.Path }))
    $controller.GetType().GetField('PickThemeExport',$instanceFlags).SetValue($controller,
        ([Func[Windows.Window,string,bool,string]]{ param($owner,$name,$separate) return $testChooser.Export }))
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
            Assert ($button.IsEnabled -and $button.ToolTip -like '*Windows contrast takes precedence*') 'contrast allows restoring System Default'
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
        Assert (!(Test-Path -LiteralPath $preference)) 'first launch follows Windows without saving an override'
        $body = $main.Content
        if ($body -is [Windows.Controls.ScrollViewer]) { $body = $body.Content }
        $corner = $button.TranslatePoint([Windows.Point]::new($button.ActualWidth, 0), $body)
        $rightInset = $body.ActualWidth - $corner.X
        Assert ($rightInset -ge 0 -and $rightInset -le 95 -and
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
            CheckRestart $mode
            Write-Output "Passed $mode mode toggle and restart"
        }
        $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
        Assert $follow.IsEnabled 'can return to Windows mode'
        $follow.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
        Pump
        AssertMode $dark
        CheckRestart 'Windows'
        CheckGallery 'Initial'
        CheckRestart 'Custom'
        Assert ([Windows.Automation.AutomationProperties]::GetHelpText($button) -like '*Sky (Light)*') 'toolbar describes paired target'
        ClickButton $button
        AssertMode $false
        Assert ($button.ToolTip -like '*Light (Sky)*') 'toggle retains palette'
        ClickButton $button
        AssertMode $true
        $reset = [Windows.Input.MouseButtonEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,0,[Windows.Input.MouseButton]::Right)
        $reset.RoutedEvent = [Windows.UIElement]::PreviewMouseRightButtonDownEvent
        $button.RaiseEvent($reset)
        Assert ($reset.Handled -and !$follow.IsEnabled) 'right-click restores System Default'
        CheckGallery 'Unlinked'
        ClickButton $button
        AssertMode $true
        Assert ($button.ToolTip -like '*Dark (Manual)*') 'unpaired switch goes to standard mode'
        CheckGallery 'Unlinked'
        Remove-Item -LiteralPath $catalogPath
        CheckGallery 'PersonalOnly'
        [IO.File]::Copy($fixturePath, $catalogPath)
        CheckGallery 'Remove'
        CheckRestart 'Edited'
        Assert ([IO.File]::ReadAllText($legacy) -ceq $legacyContent -and
            [IO.File]::ReadAllText($combined) -ceq $legacyContent -and
            [IO.File]::ReadAllText($AppearancePath) -ceq '"custom:sample-palette"') 'legacy imports and preferences untouched'
        Write-Output 'Passed upgrade, cards, keyboard, preview, contrast, management, export, removal and restart'
        [IO.File]::WriteAllText($preference, '"theme:missing"')
        CheckRestart 'Windows'
        [IO.File]::WriteAllText($themePath, '{')
        CheckRestart 'Windows'
        Assert ([IO.File]::ReadAllText($themePath) -eq '{') 'unreadable library preserved'
        Remove-Item -LiteralPath $preference
        [IO.File]::WriteAllText($AppearancePath, 'true')
        CheckRestart 'Dark'
        [IO.File]::WriteAllText($AppearancePath, 'false')
        CheckRestart 'Light'
        Write-Output 'Passed Follow Windows, retired selection fallback and legacy light/dark preferences'
    }
} finally {
    if ($dialog) { $dialog.Close() }
    if ($main -and $main.IsVisible) { $main.Close() }
    if ((Split-Path -Parent $work) -ne [IO.Path]::GetTempPath().TrimEnd([char]92) -or
        (Split-Path -Leaf $work) -notlike 'organizer-appearance-*') { throw 'Unexpected test directory.' }
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
    if (Test-Path -LiteralPath $work) { throw 'Appearance test directory remains.' }
}
