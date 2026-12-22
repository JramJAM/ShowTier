# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

# Exercise the compiled WPF entry point in a fresh STA process with an isolated profile.
param([string]$ExtractedApp)
$ErrorActionPreference = 'Stop'
$product = 'JAM ShowTier'
$portableFolder = 'ShowTier'
if ($ExtractedApp) {
    Add-Type -AssemblyName PresentationFramework
    $exe = Join-Path $ExtractedApp "$product.exe"
    $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
    if ($version.ProductName -cne $product -or $version.FileDescription -cne $product) {
        throw 'Unexpected launcher product name or title.'
    }
    $assembly = [Reflection.Assembly]::LoadFrom($exe)
    $profile = Join-Path (Split-Path -Parent $ExtractedApp) 'test-profile\presets.json'
    $assembly.GetType('AnimeOrganizer.Settings').GetField('FilePath').SetValue($null,$profile)
    $dispatcher = [Windows.Threading.Dispatcher]::CurrentDispatcher
    $check = @{ Ready = $false }
    [void]$dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle,[Action]{
        $window = [Windows.Application]::Current.MainWindow
        $check.Ready = $window.IsVisible -and $window.Title -ceq $product -and
            $window.FindName('ProductHeading').Text -ceq $product -and $null -ne $window.FindName('AppearanceButton')
        $window.Close()
    })
    [void]$assembly.EntryPoint.Invoke($null,$null)
    if (!$check.Ready) { throw 'The isolated application did not start.' }
    return
}

function Assert-PrivacyBlock([string]$case, [string]$script, [string[]]$options) {
    $ErrorActionPreference = 'Continue'
    $result = (& powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File $script @options 2>&1) -join [Environment]::NewLine
    if (!$LASTEXITCODE -or $result -notmatch 'privacy check failed' -or
        $result.Contains($label) -or $result.Contains($location) -or ($show -and $result.Contains($show))) {
        throw "Expected a private, fail-closed rejection of $case."
    }
}

function Test-ReleaseGuard {
    $checker = Join-Path $root 'tools\Test-ReleasePrivacy.ps1'
    $notes = Join-Path $work 'Release notes.md'
    [IO.File]::WriteAllText($notes, 'Safe sample notes')
    Assert-PrivacyBlock 'missing source links' $checker @('-PackagePath', $zip.FullName, '-MessageFile', $notes)
    $tag = $zip.BaseName.Split('-')[-1]
    $links = "https://github.com/JramJAM/ShowTier/archive/refs/tags/$tag.zip`nhttps://mediaarea.net/download/source/libmediainfo/26.10/libmediainfo_26.10_AllInclusive.7z"
    [IO.File]::WriteAllText($notes, $links)
    $checked = & $checker -PackagePath $zip.FullName -MessageFile $notes
    if ($checked -notlike "*$hash") { throw 'Release checker did not verify this archive.' }
    [IO.File]::WriteAllText($notes, "$links`nUnsafe sample $location")
    Assert-PrivacyBlock 'notes containing a library' $checker @('-PackagePath', $zip.FullName, '-MessageFile', $notes)

    [IO.File]::WriteAllText($notes, "$links`nNotes mentioning $show")
    Assert-PrivacyBlock 'notes containing a history-only title' $checker @('-PackagePath', $zip.FullName, '-MessageFile', $notes)

    # Each negative case starts with a clean copy of the verified archive.
    $folder = [IO.Directory]::CreateDirectory((Join-Path $work 'Test copies'))
    $copy = Join-Path $folder.FullName $zip.Name
    [IO.File]::Copy($zip.FullName, $copy)
    [IO.File]::AppendAllText($copy, $label)
    Assert-PrivacyBlock 'trailing private data' $checker @('-PackagePath', $copy)
    foreach ($case in 'extra file','duplicate','wrong case','missing file','changed manual','changed license','private executable','changed screenshot') {
        [IO.File]::Copy($zip.FullName, $copy, $true)
        $archive = [IO.Compression.ZipFile]::Open($copy, 'Update')
        try {
            $manual = $archive.GetEntry('ShowTier/app/README.md')
            switch ($case) {
                'extra file' { [void]$archive.CreateEntry('ShowTier/app/presets.json') }
                'duplicate' { [void]$archive.CreateEntry($manual.FullName) }
                'wrong case' {
                    $manual.Delete()
                    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $root 'README.md'), 'ShowTier/App/README.md')
                }
                'missing file' { $manual.Delete() }
                default {
                    $entry = switch ($case) {
                        'changed manual' { $manual }
                        'changed license' { $archive.GetEntry('ShowTier/app/LICENSE') }
                        'changed screenshot' { $archive.GetEntry('ShowTier/app/docs/screenshots/organizer.png') }
                        'private executable' { $archive.GetEntry('ShowTier/JAM ShowTier.exe') }
                    }
                    $stream = $entry.Open()
                    try {
                        if ($case -eq 'private executable') {
                            $stream.Position = $stream.Length
                            $bytes = [Text.Encoding]::Unicode.GetBytes($label)
                            $stream.Write($bytes, 0, $bytes.Length)
                        } else {
                            $first = $stream.ReadByte()
                            $stream.Position = 0
                            $stream.WriteByte($first -bxor 1)
                        }
                    } finally { $stream.Dispose() }
                }
            }
        } finally { $archive.Dispose() }
        Assert-PrivacyBlock $case $checker @('-PackagePath', $copy)
    }
    'Passed clean release, private notes, binary, support file and exact manifest checks.'
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$builder = Join-Path $root 'tools\Build.ps1'
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$name = 'organizer-package-' + [guid]::NewGuid().ToString('N')
$work = Join-Path $temp $name
if (Test-Path -LiteralPath $work) { throw 'Test directory already exists.' }
$originalData = $env:LOCALAPPDATA
try {
    $env:LOCALAPPDATA = Join-Path $work 'Local data'
    $profile = Join-Path $env:LOCALAPPDATA 'Intelligent Anime Library Organizer\presets.json'
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $profile))
    $label = 'TestPreset-' + [guid]::NewGuid().ToString('N')
    $location = 'X:' + '\TestLibrary-' + [guid]::NewGuid().ToString('N')
    # Use an existing source token as the synthetic label to simulate a leak.
    $data = @{ Presets = @(@{ Name = 'MediaMetadata'; Paths = @($location, '', '') }) }
    [IO.File]::WriteAllText($profile, ($data | ConvertTo-Json -Depth 5))
    Assert-PrivacyBlock 'private source' $builder @('-Package', '-OutputDirectory', $work)
    if (Get-ChildItem -LiteralPath $work -Force | Where-Object Name -ne 'Local data') {
        throw 'Rejected build left files in the output directory.'
    }
    $history = Join-Path (Split-Path -Parent $profile) 'MoveHistory'
    [void][IO.Directory]::CreateDirectory($history)
    $id = [guid]::NewGuid().ToString('N')
    $show = 'TestSeries-' + $id
    $move = @{
        Id = $id; Batch = [guid]::NewGuid().ToString('N'); StartedUtc = '/Date(1720123456789)/'
        Show = $show; Original = "TestStage-$id\$show"; Destination = "TestDestination-$id\$show"
        State = 1; Fingerprint = "Fixture-$id"; Note = $null
    }
    [IO.File]::WriteAllText((Join-Path $history "$id.json"), ($move | ConvertTo-Json))
    $data.Presets[0].Name = $label
    [IO.File]::WriteAllText($profile, ($data | ConvertTo-Json -Depth 5))
    $zip = & $builder -Package -OutputDirectory $work
    if ($zip.Name -cnotmatch '^JAM ShowTier-Windows-[0-9]{8}\.zip$') { throw 'Unexpected package name.' }
    $hash = (Get-FileHash -LiteralPath $zip.FullName).Hash
    Test-ReleaseGuard
    $blocked = $false
    try { & $builder -Package -OutputDirectory $work } catch { $blocked = $_.Exception.Message -like 'Output already exists*' }
    if (!$blocked -or (Get-FileHash -LiteralPath $zip.FullName).Hash -ne $hash) { throw 'ZIP overwrite protection failed.' }
    $outside = Join-Path $work "Moved $([char]0x3A9) folder"
    [IO.Compression.ZipFile]::ExtractToDirectory($zip.FullName, $outside)
    $folder = Join-Path $outside $portableFolder
    $expected = @("$product.exe",'app\README.md','app\LICENSE','app\MediaInfo.dll','app\MediaInfo.License.html')
    # The package also carries the original light Linux capture. Only dark captures appear in the guide.
    $manualScreens = @('docs/screenshots/organizer.png','docs/screenshots/color-themes.png')
    $manual = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $folder 'app\README.md')
    $images = @([regex]::Matches($manual, '!\[[^\]\r\n]+\]\(([^)]+)\)') | ForEach-Object { $_.Groups[1].Value })
    if (Compare-Object $manualScreens $images -CaseSensitive) { throw 'Unexpected or missing manual screenshots.' }
    foreach ($image in $manualScreens + 'docs/screenshots/linux.png') {
        $expected += 'app\' + $image.Replace('/','\')
    }
    $manifest = Get-ChildItem -LiteralPath $outside -Recurse -File -Force | ForEach-Object { $_.FullName.Substring($outside.Length+1) }
    if (Compare-Object ($expected | ForEach-Object { "$portableFolder\$_" }) $manifest -CaseSensitive) { throw 'Unexpected portable files.' }
    foreach ($file in $expected[1..($expected.Count-1)]) {
        $source = if ($file -in 'app\README.md','app\LICENSE') { Split-Path $file -Leaf } elseif ($file.StartsWith('app\docs\')) { $file.Substring('app\'.Length) } else { Join-Path 'assets' (Split-Path $file -Leaf) }
        if ((Get-FileHash -LiteralPath (Join-Path $root $source)).Hash -ne
            (Get-FileHash -LiteralPath (Join-Path $folder $file)).Hash) { throw "Unexpected $file." }
    }
    $lock = $null
    if ([Threading.Mutex]::TryOpenExisting('Local\IntelligentAnimeLibraryOrganizer',[ref]$lock)) {
        $lock.Dispose()
        throw 'Close the running organizer before the startup check.'
    }
    & powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -STA -File $PSCommandPath -ExtractedApp $folder
    if ($LASTEXITCODE) { throw 'Entry point check failed.' }
    foreach ($test in 'Appearance','MediaInfo','Staging') {
        & powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -STA -File (Join-Path $PSScriptRoot "Test-$test.ps1") -AppFolder $folder
        if ($LASTEXITCODE) { throw "Packaged $test failed." }
    }
    "Passed isolated startup, package manifest, dependency, license, manual and collision checks. SHA256 $hash"
} finally {
    $env:LOCALAPPDATA = $originalData
    if (Test-Path -LiteralPath $work) {
        $item = Get-Item -LiteralPath $work -Force
        if ($item.FullName -ne [IO.Path]::Combine($temp,$name) -or
            ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected test directory.' }
        Remove-Item -LiteralPath $item.FullName -Recurse -Force
        if (Test-Path -LiteralPath $work) { throw 'Test workspace remains.' }
    }
}
