# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Run in Windows PowerShell -STA after building the organizer.
param([string]$AppFolder = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\windows\ShowTier'))
$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $AppFolder 'JAM ShowTier.exe'))
$organizer = $assembly.GetType('AnimeOrganizer.Organizer')
$criteriaType = $assembly.GetType('AnimeOrganizer.TierCriteria')
$criteria = $criteriaType.GetConstructors()[0].Invoke(@(40L, 20L, 40L, 20L))
$mode = [Enum]::Parse($assembly.GetType('AnimeOrganizer.SortingMode'), 'FileSize')
$token = [Threading.CancellationToken]::None
$progress = [Progress[string]]::new()
$temp = [IO.Path]::GetTempPath()
$fixture = Join-Path $temp ('organizer-staging-' + [Guid]::NewGuid().ToString('N'))

function Assert($condition, $message) { if (!$condition) { throw $message } }
function Normalize([string[]]$inputs) {
    return ,$organizer.GetMethod('NormalizePaths').Invoke($null, (, $inputs))
}
function Scan([string[]]$locations, [int]$workers) {
    return ,$organizer.GetMethod('Scan').Invoke($null, @($locations, $mode, $criteria, $null, $workers, $token, $progress))
}
function Add-Episode($root, $show, $file, $bytes) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path $root $show))
    [IO.File]::WriteAllBytes((Join-Path $folder.FullName $file), [byte[]]::new($bytes))
}
function Assert-PreviewWeights($item, $tierWeight) {
    $grid.ScrollIntoView($item)
    $grid.UpdateLayout()
    $presenter = ($grid.Columns | Where-Object Header -eq 'Show folder').GetCellContent($item)
    # The template displays a separate accessibility label beside the show name.
    $panel = [Windows.Media.VisualTreeHelper]::GetChild($presenter, 0)
    $name = $panel.Children | Where-Object Text -eq $item.Show
    Assert ($name -and $name.FontWeight -eq [Windows.FontWeights]::Bold) "Expected bold folder name for $($item.Status)."
    foreach ($header in 'Current','Destination') {
        $text = ($grid.Columns | Where-Object Header -eq $header).GetCellContent($item)
        Assert ($text.Text -eq $item.$header -and $text.FontWeight -eq $tierWeight) "Expected $tierWeight $header for $($item.Status)."
    }
    $noteCell = ($grid.Columns | Where-Object Header -eq 'Note').GetCellContent($item)
    $note = [Windows.Media.VisualTreeHelper]::GetChild($noteCell, 0)
    Assert ($note.Text -eq $item.Note -and $note.FontWeight -eq $tierWeight) "Note should match tier weight for $($item.Status)."
    $decisionCell = ($grid.Columns | Where-Object Header -eq 'Decision').GetCellContent($item)
    $decision = [Windows.Media.VisualTreeHelper]::GetChild($decisionCell, 0).Children[1]
    $weight = if ($item.Decision -eq 'Keep') { [Windows.FontWeights]::Normal } else { [Windows.FontWeights]::Bold }
    Assert ($decision.Text -eq $item.Decision -and $decision.FontWeight -eq $weight) "Expected $weight decision for $($item.Decision)."
}
function Invoke-WindowButton($name) {
    $button = $window.FindName($name)
    Assert ($button.IsVisible -and $button.IsEnabled) "Unavailable button: $name"
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    $window.UpdateLayout()
}
function Wait-ForDock {
    $pending = $controllerType.GetMethod('WaitForReviewDockAsync',$instance).Invoke($controller,$null)
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    while (!$pending.IsCompleted -and [DateTime]::UtcNow -lt $deadline) {
        $window.Dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::ApplicationIdle)
        Start-Sleep -Milliseconds 10
    }
    Assert $pending.IsCompleted 'The review panel did not settle.'
    [void]$pending.GetAwaiter().GetResult()
    $window.UpdateLayout()
}
function Wait-ForOperation {
    $field = $controllerType.GetField('operation',$instance)
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    while ($field.GetValue($controller) -and [DateTime]::UtcNow -lt $deadline) {
        $window.Dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::ApplicationIdle)
        Start-Sleep -Milliseconds 10
    }
    Assert (!$field.GetValue($controller)) 'The operation did not complete.'
    Wait-ForDock
}
function Confirm-FixtureOperation($name, $title) {
    $response = @{ Shown = $false }
    [void]$window.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
        $dialog = $window.OwnedWindows | Where-Object IsVisible | Select-Object -Last 1
        if ($dialog) {
            $response.Shown = $dialog.Title -eq $title
            $dialog.DialogResult = $response.Shown
        }
    })
    Invoke-WindowButton $name
    Assert $response.Shown "Expected confirmation for $name."
    Wait-ForOperation
}

try {
    $roots = [string[]]@('Gigas','High','Low','Staging' | ForEach-Object {
        [IO.Directory]::CreateDirectory((Join-Path $fixture $_)).FullName
    })
    $roots = Normalize $roots
    $staging = $roots[3]
    $libraries = Normalize ($roots[0..2] + ' ')
    Assert ($libraries.Length -eq 3) 'A blank Staging path should scan three libraries.'
    foreach ($invalid in $roots[1], (Join-Path $roots[0] 'nested'), $fixture) {
        $rejected = $false
        try { Normalize ($libraries + $invalid) }
        catch [IO.IOException] { $rejected = $true }
        Assert $rejected 'Staging must be separate from all library roots.'
    }

    foreach ($show in 'Large','Medium','Small') {
        $bytes = @{Large=40; Medium=20; Small=10}[$show]
        Add-Episode $staging $show 'Episode.mkv' $bytes
        Add-Episode $staging $show 'Trailer.mkv' 1
    }
    Add-Episode $roots[1] 'Library show' 'Episode.mkv' 10
    $withoutStaging = Scan $libraries 1
    Assert ($withoutStaging.Count -eq 1 -and $withoutStaging[0].Destination -eq 'Low') 'Three-library scan changed.'
    $rows = Scan $roots 4
    $incoming = @($rows | Where-Object Current -eq 'Staging')
    Assert ($incoming.Count -eq 3) 'Scan should include all staged shows.'
    $historyType = $assembly.GetType('AnimeOrganizer.MoveHistory')
    $history = $historyType.GetConstructors()[0].Invoke(@([IO.Path]::Combine($fixture, 'history')))
    $batch = [Guid]::NewGuid().ToString('N')
    foreach ($row in $incoming) {
        $destination = @{Large='Gigas'; Medium='High'; Small='Low'}[$row.Show]
        Assert ($row.SelectedForMove -and $row.Destination -eq $destination) "Unexpected preview for $($row.Show)."
        $history.RecordMove($row, $batch, $token, $progress)
        Assert (Test-Path -LiteralPath (Join-Path $fixture "$destination\$($row.Show)\Trailer.mkv")) 'Whole folder should move.'
    }
    Assert ([IO.Directory]::GetFileSystemEntries($staging).Count -eq 0) 'Staging should be empty after applying all staged moves.'
    $records = $history.Load()
    Assert ($records.Count -eq 3) 'Missing move history.'
    foreach ($record in $records) {
        $history.Undo($record, $token, $progress)
        Assert (Test-Path -LiteralPath (Join-Path $staging "$($record.Show)\Episode.mkv")) 'Undo should restore the staged episode.'
    }

    Add-Episode $roots[0] 'Large' 'Existing.mkv' 40
    Add-Episode $staging 'Small' 'Second.mkv' 40
    $rows = Scan $roots 1
    $duplicate = $rows | Where-Object { $_.Current -eq 'Staging' -and $_.Show -eq 'Large' }
    $tie = $rows | Where-Object Show -eq 'Small'
    Assert ($duplicate.Status -eq 'Review' -and $duplicate.HasDuplicateMergeConflict) 'Occupied destination should require review.'
    Assert ($tie.Status -eq 'Review' -and !$tie.SelectedForMove) 'A staged tie should require review.'
    Assert ('Staging' -notin $rows.Destination) 'Staging cannot be a sort destination.'
    Write-Output 'Passed optional Staging, separate roots, all three destinations, whole-folder moves, undo, ties and collisions.'

    Add-Type -AssemblyName PresentationFramework
    $settingsType = $assembly.GetType('AnimeOrganizer.Settings')
    $presetFile = [IO.Path]::Combine($fixture, 'presets.json')
    $settingsType.GetField('FilePath').SetValue($null, $presetFile)
    $legacy = @{Selected='Legacy'; Presets=@(@{Name='Legacy'; Paths=$libraries})}
    [IO.File]::WriteAllText($presetFile, ($legacy | ConvertTo-Json -Depth 5))
    $app = New-Object Windows.Application
    [Threading.SynchronizationContext]::SetSynchronizationContext(
        [Windows.Threading.DispatcherSynchronizationContext]::new($app.Dispatcher))
    $controllerType = $assembly.GetType('AnimeOrganizer.MainWindow')
    $instance = [Reflection.BindingFlags]'NonPublic, Instance'
    $constructor = $controllerType.GetConstructor($instance, $null, [type[]]@([string]), $null)
    $controller = $constructor.Invoke(@([IO.Path]::Combine($fixture, 'appearance.json')))
    $window = $controller.Window
    $window.WindowStartupLocation = 'Manual'
    $window.Left = -16000
    $window.ShowActivated = $false
    $window.Show()
    $window.UpdateLayout()
    $stageBox = $window.FindName('StagingPath')
    $presets = $window.FindName('PresetPicker')
    Assert ($window.FindName('GigasPath').Text -eq $roots[0] -and $stageBox.Text -eq '') 'Legacy preset did not load.'
    $origin = [Windows.Point]::new(0,0)
    $sidebar = $window.FindName('LocationsCard')
    $splitter = $window.FindName('LocationSplitter')
    $grid = $window.FindName('ResultGrid')
    if (!$sidebar.IsVisible) { Invoke-WindowButton 'ExpandSidebar' }
    $parallel = $window.FindName('ParallelPicker')
    $label = $window.FindName('ParallelLabel')
    Assert ($label.IsVisible -and $label.Content -ceq 'Parallel Scan' -and $label.Target -eq $parallel) 'Expected visible Parallel Scan label.'
    Assert ([Windows.Automation.AutomationProperties]::GetName($parallel) -ceq 'Parallel Scan') 'Expected accessible Parallel Scan name.'
    $stagePoint = $stageBox.TranslatePoint($origin,$window)
    $workers = $parallel.TranslatePoint($origin,$window)
    Assert ($workers.Y -gt $stagePoint.Y -and $stagePoint.X -lt $sidebar.ActualWidth) 'Staging belongs with the library paths above the limits and Parallel Scan.'
    foreach ($tier in 'Gigas','High','Low','Staging') {
        $field = $window.FindName($tier + 'Path')
        $picker = $window.FindName('Browse' + $tier)
        $offset = $picker.TranslatePoint($origin,$field)
        Assert (!$field.IsReadOnly -and $field.ActualWidth -gt 0 -and $picker.IsVisible) "Missing editable location or picker: $tier"
        Assert ($offset.X -ge $field.ActualWidth -and $offset.X -le $field.ActualWidth + 15 -and
            [Math]::Abs($offset.Y + ($picker.ActualHeight - $field.ActualHeight) / 2) -lt 4) "Picker should sit directly beside the $tier path."
        Assert ($picker.Content -notmatch 'Browse' -and [Windows.Automation.AutomationProperties]::GetName($picker)) "Expected compact named picker: $tier"
    }
    $reviewPane = $window.FindName('ReviewPane')
    foreach ($width in 1296,1024) {
        $window.Width = $width
        $window.UpdateLayout()
        $wide = $window.FindName('Workspace').ActualWidth -ge 1200
        $previewWidth = $grid.ActualWidth
        Assert ($splitter -is [Windows.Controls.GridSplitter] -and $previewWidth -gt $sidebar.ActualWidth * 2) 'Expected a wide preview and adjustable sidebar.'
        Assert ($reviewPane.IsVisible -eq $wide) 'Only wide layouts should show both side panes.'
        Invoke-WindowButton 'CollapseSidebar'
        Assert (!$sidebar.IsVisible -and !$splitter.IsVisible -and !$stageBox.IsVisible) 'Collapse should hide all four paths.'
        Assert ($reviewPane.IsVisible -and $grid.ActualWidth -ge 630) 'Review should be available beside the results.'
        if ($wide) {
            Assert ($grid.ActualWidth -gt $previewWidth) 'Closing settings should widen the preview when review stays open.'
        } else {
            Invoke-WindowButton 'CloseReview'
            Assert (!$reviewPane.IsVisible -and $grid.ActualWidth -gt $previewWidth) 'Closing both panes should widen the compact preview.'
            Invoke-WindowButton 'OpenReview'
        }
        Invoke-WindowButton 'ExpandSidebar'
        Assert ($sidebar.IsVisible -and $splitter.IsVisible -and $reviewPane.IsVisible -eq $wide -and
            [Math]::Abs($grid.ActualWidth - $previewWidth) -lt 2) 'Expand should restore the split.'
    }
    $window.Width = $window.MinWidth
    $window.UpdateLayout()
    foreach ($name in 'StagingPath','BrowseStaging','PresetActions','SearchBox') {
        $control = $window.FindName($name)
        $right = $control.TranslatePoint([Windows.Point]::new($control.ActualWidth,0),$window.Content)
        Assert ($control.ActualWidth -gt 0 -and $right.X -le $window.Content.ActualWidth + 1) "Clipped control: $name"
    }
    $actions = $window.FindName('PresetActions').ContextMenu.Items
    $save = $actions | Where-Object Name -eq 'SavePreset'
    $delete = $actions | Where-Object Name -eq 'DeletePreset'
    Assert ($save.IsEnabled -and $delete.IsEnabled) 'Preset actions should offer Save and Delete.'
    $stageBox.Text = $staging
    [void]$window.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
        $dialog = @($window.OwnedWindows | Where-Object IsVisible)[0]
        $dialog.Content.Children[1].Text = 'With staging'
        $dialog.DialogResult = $true
    })
    $save.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
    $saved = $settingsType.GetMethod('Load').Invoke($null,$null)
    Assert (($saved.Presets | Where-Object Name -eq 'With staging').Paths[3] -eq $staging) 'Preset should save Staging.'
    $presets.SelectedItem = $presets.Items | Where-Object Name -eq 'Legacy'
    Assert ($stageBox.Text -eq '') 'Switching to a legacy preset should clear Staging.'
    $window.FindName('QuickPreset').SelectedItem = $presets.Items | Where-Object Name -eq 'With staging'
    Assert ($stageBox.Text -eq $staging) 'Switching back should restore Staging.'
    Write-Output 'Passed window layout, loading a legacy preset, saving Staging and switching presets.'

    # Exercise the same busy state and results view as a scan with the rows above.
    [void]$controllerType.GetMethod('StartOperation',$instance).Invoke($controller,@('Scanning'))
    try {
        Assert (!$stageBox.IsEnabled -and !$window.FindName('BrowseStaging').IsEnabled) 'Staging must be locked during scans and moves.'
        $controllerType.GetField('rows',$instance).SetValue($controller,$rows)
        $controllerType.GetField('scannedRoots',$instance).SetValue($controller,$roots)
    } finally {
        $controllerType.GetMethod('FinishOperation',$instance).Invoke($controller,$null)
    }
    Assert ($stageBox.IsEnabled -and $window.FindName('BrowseStaging').IsEnabled) 'Staging should unlock after scanning.'
    $window.Width = 1296
    Invoke-WindowButton 'CollapseSidebar'
    $grid.SelectedItem = $duplicate
    Invoke-WindowButton 'NextReview'
    Assert ($grid.SelectedItem -eq $tie -and $window.FindName('EpisodeChart').Children.Count -gt 0) 'Navigate to a review with an episode chart.'
    Invoke-WindowButton 'AssignHigh'
    Assert ($tie.Decision -eq 'Manual move' -and $tie.SelectedForMove) 'The dock should queue an override only.'
    Invoke-WindowButton 'RestoreReview'
    Assert ($tie.Status -eq 'Review' -and !$tie.SelectedForMove) 'Restore the original review.'
    Invoke-WindowButton 'PreviousReview'
    Assert ($grid.SelectedItem -eq $duplicate) 'Back to the original conflict.'
    Invoke-WindowButton 'PreviewMerge'
    Wait-ForDock
    Assert ($window.FindName('CompareHost').IsVisible -and $window.FindName('ComparisonGrid').Items.Count -gt 0) 'Show read-only merge coverage in place.'
    $grid.SelectedItem = $tie
    Invoke-WindowButton 'HistoryButton'
    Wait-ForDock
    Assert ($window.FindName('HistoryHost').IsVisible -and !$window.FindName('UndoSelectedButton').IsEnabled) 'Empty history disables undo.'
    Assert (!$window.FindName('ComparisonGrid').Items.Count) 'A canceled comparison must not repopulate the hidden panel.'
    Invoke-WindowButton 'CloseReview'
    Assert (!$window.FindName('ReviewPane').IsVisible) 'Hide review tools.'
    Invoke-WindowButton 'OpenReview'
    Invoke-WindowButton 'DecisionButton'
    Assert ($grid.SelectedItem -eq $tie -and $window.FindName('DecisionHost').IsVisible) 'Reopen review tools without losing selection.'
    Write-Output 'Passed docked decision, override, review navigation, comparison, cancellation and history.'
    $noteColumn = $grid.Columns | Where-Object Header -eq 'Note'
    Assert ($noteColumn.Visibility -eq 'Collapsed') 'Notes should start in Decision.'
    $noteColumn.Visibility = 'Visible'
    $window.UpdateLayout()
    Assert ('Note' -in $grid.Columns.Header -and $tie.Note -and $duplicate.Note) 'Expected a Note column with review reasons.'
    $keep = $rows | Where-Object Status -eq 'Keep'
    $move = $rows | Where-Object Show -eq 'Library show'
    Assert-PreviewWeights $keep ([Windows.FontWeights]::Normal)
    Assert-PreviewWeights $move ([Windows.FontWeights]::Bold)
    Assert-PreviewWeights $tie ([Windows.FontWeights]::Normal)
    Assert-PreviewWeights $duplicate ([Windows.FontWeights]::Normal)
    $static = [Reflection.BindingFlags]'NonPublic, Static'
    $refresh = $controllerType.GetMethod('UpdateView',$instance)
    $organizer.GetMethod('QueueReviewMove',$static).Invoke($null,@($tie.PSObject.BaseObject,1,$roots,$rows))
    $refresh.Invoke($controller,$null)
    Assert-PreviewWeights $tie ([Windows.FontWeights]::Bold)
    $organizer.GetMethod('ClearReviewOverride',$static).Invoke($null,(, $tie.PSObject.BaseObject))
    $refresh.Invoke($controller,$null)
    Assert-PreviewWeights $tie ([Windows.FontWeights]::Normal)
    $search = $window.FindName('SearchBox')
    $filter = $window.FindName('FilterPicker')
    $search.Text = 'aRG'
    Assert ($grid.Items.Count -eq 2) 'Search should find both Large folders by partial name, ignoring case.'
    $filter.SelectedIndex = 2
    Assert ($grid.Items.Count -eq 1 -and $grid.Items[0] -eq $duplicate) 'Search should combine with the review filter.'
    Assert ($window.FindName('ShowHidden').IsVisible) 'Checked moves outside this view need a visible warning.'
    $search.Text = 'edium'
    Assert ($grid.Items.Count -eq 0 -and $window.FindName('EmptyOverlay').IsVisible) 'Expected no matches.'
    $filter.SelectedIndex = 0
    Assert ($grid.Items.Count -eq 1 -and $grid.Items[0].Show -eq 'Medium') 'Changing the result filter should retain search.'
    Invoke-WindowButton 'ClearMoves'
    Assert ($true -notin $rows.SelectedForMove) 'Clear checks should include hidden moves.'
    Assert-PreviewWeights $grid.Items[0] ([Windows.FontWeights]::Bold)
    Write-Output 'Passed rendered folder, tier, note and decision weights for kept, moving, unchecked, review, overridden and restored rows.'
    Invoke-WindowButton 'SelectMoves'
    Assert (@($rows | Where-Object { $_.SelectedForMove -ne $_.CanSelect }).Count -eq 0) 'Select all should check every eligible move, including hidden ones.'
    $stageBox.Clear()
    Assert ($grid.Items.Count -eq 0 -and !$search.Text) 'Editing Staging should clear the scan and search.'
    Write-Output 'Passed busy-state protection, decision notes, combined search and filters, check selection and preview reset.'

    # Run the real window commands against the disposable library. A search
    # leaves one move out of sight while the confirmation covers both.
    $stageBox.Text = $staging
    foreach ($field in 'GigasOver','HighMax') { $window.FindName($field).Text = '0.00000004' }
    foreach ($field in 'HighMin','LowUnder') { $window.FindName($field).Text = '0.00000002' }
    Invoke-WindowButton 'ScanButton'
    Wait-ForOperation
    $search.Text = 'Medium'
    Assert ($grid.Items.Count -eq 1 -and $window.FindName('ShowHidden').Content -eq '1 hidden') 'Count hidden checks after scan.'
    Confirm-FixtureOperation 'ApplyButton' 'Apply planned moves'
    Assert (Test-Path -LiteralPath (Join-Path $roots[1] 'Medium\Trailer.mkv')) 'Move checked folder from search.'
    Assert (Test-Path -LiteralPath (Join-Path $roots[2] 'Library show\Episode.mkv')) 'Move hidden checked folder.'
    Invoke-WindowButton 'HistoryButton'
    Wait-ForDock
    $page = $window.FindName('HistoryGrid')
    Assert ($page.Items.Count -eq 2 -and $window.FindName('UndoSelectedButton').IsEnabled) 'Show both moves in history.'
    Confirm-FixtureOperation 'UndoSelectedButton' 'Undo moves'
    Assert (!$grid.Items.Count -and $window.FindName('UndoBatchButton').IsEnabled) 'Refresh after undo and keep the remaining batch available.'
    Confirm-FixtureOperation 'UndoBatchButton' 'Undo moves'
    Assert (Test-Path -LiteralPath (Join-Path $staging 'Medium\Trailer.mkv')) 'Undo restores the entire staged folder.'
    Assert (Test-Path -LiteralPath (Join-Path $roots[1] 'Library show\Episode.mkv')) 'Undo restores the other library folder.'
    Assert (!$window.FindName('UndoBatchButton').IsEnabled) 'Cannot undo a completed batch twice.'
    Write-Output 'Passed native scan, hidden checked moves, history and both undo commands.'
} finally {
    if ($window) { $window.Close() }
    $resolved = [IO.Path]::GetFullPath($fixture)
    if ([IO.Path]::GetDirectoryName($resolved) -eq $temp.TrimEnd('\') -and
        [IO.Path]::GetFileName($resolved) -match '^organizer-staging-[a-f0-9]{32}$' -and [IO.Directory]::Exists($resolved)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
