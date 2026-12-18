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

Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$builder = Join-Path $root 'tools\Build.ps1'
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$name = 'organizer-package-' + [guid]::NewGuid().ToString('N')
$work = Join-Path $temp $name
if (Test-Path -LiteralPath $work) { throw 'Test directory already exists.' }
try {
    [void][IO.Directory]::CreateDirectory($work)
    $zip = & $builder -Package -OutputDirectory $work
    if ($zip.Name -cnotmatch '^JAM ShowTier-[0-9]{8}\.zip$') { throw 'Unexpected package name.' }
    $hash = (Get-FileHash -LiteralPath $zip.FullName).Hash
    $blocked = $false
    try { & $builder -Package -OutputDirectory $work } catch { $blocked = $_.Exception.Message -like 'Output already exists*' }
    if (!$blocked -or (Get-FileHash -LiteralPath $zip.FullName).Hash -ne $hash) { throw 'ZIP overwrite protection failed.' }
    $outside = Join-Path $work "Moved $([char]0x3A9) folder"
    [IO.Compression.ZipFile]::ExtractToDirectory($zip.FullName, $outside)
    $folder = Join-Path $outside $portableFolder
    $expected = @("$product.exe",'app\README.md','app\MediaInfo.dll','app\MediaInfo.License.html')
    $screens = @('docs/screenshots/organizer.png','docs/screenshots/color-themes.png')
    $manual = Get-Content -Raw -LiteralPath (Join-Path $folder 'app\README.md')
    foreach ($image in $screens) {
        if (!$manual.Contains("]($image)")) { throw 'Missing screenshot reference.' }
        $expected += 'app\' + $image.Replace('/','\')
    }
    $manifest = Get-ChildItem -LiteralPath $outside -Recurse -File -Force | ForEach-Object { $_.FullName.Substring($outside.Length+1) }
    if (Compare-Object ($expected | ForEach-Object { "$portableFolder\$_" }) $manifest -CaseSensitive) { throw 'Unexpected portable files.' }
    foreach ($file in $expected[1..($expected.Count-1)]) {
        $source = if ($file -eq 'app\README.md') { 'README.md' } elseif ($file.StartsWith('app\docs\')) { $file.Substring('app\'.Length) } else { Join-Path 'assets' (Split-Path $file -Leaf) }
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
    if (Test-Path -LiteralPath $work) {
        $item = Get-Item -LiteralPath $work -Force
        if ($item.FullName -ne [IO.Path]::Combine($temp,$name) -or
            ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected test directory.' }
        Remove-Item -LiteralPath $item.FullName -Recurse -Force
        if (Test-Path -LiteralPath $work) { throw 'Test workspace remains.' }
    }
}
