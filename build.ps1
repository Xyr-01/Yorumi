param([switch]$Test, [switch]$Preview, [switch]$Local, [switch]$Package, [switch]$Next, [switch]$Release, [switch]$Full)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if ($Release -and ($Preview -or $Local -or $Next)) { throw 'Use -Release on its own or with -Test.' }
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$edition = if ($Full) { 'Full' } else { 'Portable' }
$dist = if ($Release) { 'releases' } elseif ($Full -and $Next) { 'build\next-full' } elseif ($Full) { 'dist-full' } elseif ($Next) { 'dist-next' } elseif ($Local) { 'dist-local' } elseif ($Preview) { 'dist-preview' } else { 'dist' }
New-Item -ItemType Directory -Force -Path build,$dist,build\Temp | Out-Null
$env:TEMP = $env:TMP = Join-Path $PSScriptRoot 'build\Temp'
$refs = @('/nologo','/codepage:65001','/optimize+','/platform:x64',"/r:$fw\WPF\PresentationCore.dll","/r:$fw\WPF\PresentationFramework.dll","/r:$fw\WPF\WindowsBase.dll",'/r:System.Xaml.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Xml.Linq.dll','/resource:src\Main.xaml,Main.xaml')
$refs += '/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:System.Security.dll','/resource:src\Playback.xaml,Playback.xaml'
if ($Full) { $refs += '/define:FULL' }
& (Join-Path $PSScriptRoot 'MakeIcon.ps1')
$refs += '/resource:src\profile\Ruby.ico,Ruby.ico','/resource:src\profile\Murasame.ico,Murasame.ico'
if($Full){foreach($f in Get-ChildItem src\profile -File | Where-Object Extension -in '.lua','.conf'){$refs+="/resource:$($f.FullName),$($f.Name)"}}
$refs += '/resource:build\Rose.ico,Rose.ico','/resource:build\Jade.ico,Jade.ico'
& "$fw\csc.exe" @refs /target:winexe /win32icon:build\app.ico /out:build\Yorumi.exe src\*.cs
if ($LASTEXITCODE) { throw 'Build failed' }
if ($Test) {
    & "$fw\csc.exe" @refs /target:exe /main:Tests /out:build\Tests.exe src\*.cs tests\*.cs
    if ($LASTEXITCODE) { throw 'Test build failed' }
    & .\build\Tests.exe
    if ($LASTEXITCODE) { throw 'Tests failed' }
}
$source = Join-Path $PSScriptRoot 'build\Yorumi.exe'
$info = (Get-Item -LiteralPath $source).VersionInfo
$version = $info.ProductVersion
if ($version -notmatch '^\d+\.\d+\.\d+(-preview\.\d+)?$' -or
    $version.Split('-')[0] -ne ([version]$info.FileVersion).ToString(3)) {
    throw 'Check the assembly product and file versions before packaging.'
}
function New-ReleaseZip {
    param([string]$Folder)
    # A fresh staging directory ensures no runtime files, caches or existing app profiles can leak.
    $stage = New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot ('build\release-'+[Guid]::NewGuid().ToString('N')))
    Copy-Item -LiteralPath $source,(Join-Path $PSScriptRoot 'README.md') -Destination $stage.FullName
    if ($Full) { & (Join-Path $PSScriptRoot 'PrepareTools.ps1') -Destination $stage.FullName }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    Add-Type -AssemblyName System.IO.Compression
    $zip = Join-Path $Folder "Yorumi-$version-$edition-Windows-x64.zip"
    $tmp = Join-Path $stage.Parent.FullName ($stage.Name+'.zip')
    $archive = [IO.Compression.ZipFile]::Open($tmp,[IO.Compression.ZipArchiveMode]::Create)
    try {
        $items = @(Get-ChildItem -LiteralPath $stage.FullName -File -Recurse -Force)
        if (($Full -and $items.Count -ne 12) -or (!$Full -and $items.Count -ne 2)) {throw 'Unexpected package contents'}
        foreach($item in $items){
            $name=$item.FullName.Substring($stage.FullName.Length+1).Replace('\','/')
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$item.FullName,$name,[IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    } finally { $archive.Dispose() }
    if (Test-Path -LiteralPath $zip) { [IO.File]::Replace($tmp,$zip,($tmp+'.previous')) }
    else { [IO.File]::Move($tmp,$zip) }
    Get-FileHash -LiteralPath $zip -Algorithm SHA256
}
if ($Release) {
    $folder = New-Item -ItemType Directory -Force -Path (Join-Path $dist "v$version")
    New-ReleaseZip -Folder $folder.FullName
    return
}
if ($Full) { & (Join-Path $PSScriptRoot 'PrepareTools.ps1') -Destination (Resolve-Path -LiteralPath $dist).Path }
$target = Join-Path $PSScriptRoot "$dist\Yorumi.exe"
$staged = Join-Path $PSScriptRoot "$dist\Yorumi.new"
Copy-Item -LiteralPath $source -Destination $staged
if (Test-Path -LiteralPath $target) {
    $backup = Join-Path $PSScriptRoot ('build\previous-' + [Guid]::NewGuid().ToString('N') + '.exe')
    [System.IO.File]::Replace($staged, $target, $backup)
} else {
    [System.IO.File]::Move($staged, $target)
}
Get-Item -LiteralPath $target | Select-Object FullName,Length

if ($Package) { New-ReleaseZip -Folder (Resolve-Path -LiteralPath $dist).Path }
