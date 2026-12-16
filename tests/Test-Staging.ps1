# Run in Windows PowerShell -STA after building the organizer.
param([string]$AppFolder = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\windows\Video Library Organizer'))
$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $AppFolder 'Video Library Organizer.exe'))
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
    $sortMode = $window.FindName('ModePicker')
    $presets = $window.FindName('PresetPicker')
    Assert ($window.FindName('GigasPath').Text -eq $roots[0] -and $stageBox.Text -eq '') 'Legacy preset did not load.'
    $origin = [Windows.Point]::new(0,0)
    $m = $sortMode.TranslatePoint($origin,$window)
    $s = $stageBox.TranslatePoint($origin,$window)
    $p = $presets.TranslatePoint($origin,$window)
    Assert ($m.X + $sortMode.ActualWidth -lt $s.X -and $s.X + $stageBox.ActualWidth -lt $p.X -and [Math]::Abs($s.Y - $p.Y) -lt 3) "Unexpected default layout: mode $m, Staging $s, preset $p at width $($window.ActualWidth)."
    $window.Width = $window.MinWidth
    $window.UpdateLayout()
    foreach ($name in 'StagingPath','BrowseStaging','DeletePreset') {
        $control = $window.FindName($name)
        $position = $control.TranslatePoint($origin,$window.Content)
        Assert ($position.X -ge 0 -and $position.X + $control.ActualWidth -le $window.Content.ActualWidth) "Clipped control: $name"
    }
    $stageBox.Text = $staging
    [void]$window.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{
        $dialog = @($window.OwnedWindows | Where-Object IsVisible)[0]
        $dialog.Content.Children[1].Text = 'With staging'
        $dialog.DialogResult = $true
    })
    $controllerType.GetMethod('SavePreset',$instance).Invoke($controller,$null)
    $saved = $settingsType.GetMethod('Load').Invoke($null,$null)
    Assert (($saved.Presets | Where-Object Name -eq 'With staging').Paths[3] -eq $staging) 'Preset should save Staging.'
    $presets.SelectedItem = $presets.Items | Where-Object Name -eq 'Legacy'
    Assert ($stageBox.Text -eq '') 'Switching to a legacy preset should clear Staging.'
    $presets.SelectedItem = $presets.Items | Where-Object Name -eq 'With staging'
    Assert ($stageBox.Text -eq $staging) 'Switching back should restore Staging.'
    Write-Output 'Passed window layout, loading a legacy preset, saving Staging and switching presets.'
} finally {
    if ($window) { $window.Close() }
    $resolved = [IO.Path]::GetFullPath($fixture)
    if ([IO.Path]::GetDirectoryName($resolved) -eq $temp.TrimEnd('\') -and
        [IO.Path]::GetFileName($resolved) -match '^organizer-staging-[a-f0-9]{32}$' -and [IO.Directory]::Exists($resolved)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
