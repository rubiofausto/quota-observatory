param(
    [string]$AquariumRoot,
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (!$AquariumRoot) { $AquariumRoot = 'D:\鱼缸管理' }
if (!$OutputPath) { $OutputPath = Join-Path $root 'dist\余量观测台.exe' }

$dist = Split-Path -Parent $OutputPath
$null = New-Item -ItemType Directory -Path $dist -Force

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$metadata = Join-Path $env:WINDIR 'System32\WinMetadata'
$compiler = Join-Path $framework 'csc.exe'
$sources = Get-ChildItem -LiteralPath (Join-Path $root '源码') -Filter '*.cs' | ForEach-Object FullName
$references = @(
    'System.Net.Http.dll', 'System.Web.Extensions.dll', 'System.IO.Compression.dll'
    (Join-Path $framework 'System.Runtime.dll')
    (Join-Path $framework 'System.Runtime.WindowsRuntime.dll')
    (Join-Path $metadata 'Windows.Devices.winmd')
    (Join-Path $metadata 'Windows.Foundation.winmd')
    (Join-Path $root 'Microsoft.Web.WebView2.Core.dll')
    (Join-Path $root 'Microsoft.Web.WebView2.WinForms.dll')
) | ForEach-Object { "/reference:$_" }
$resources = @(
    "/resource:$root\界面\device-battery.js,TabletBattery.js"
    "/resource:$root\界面\device-battery.css,TabletBattery.css"
    "/resource:$root\界面\devices\deathadder-v2-x.png,TabletBattery.mouse.png"
    "/resource:$root\界面\devices\mchose-k99-v2.png,TabletBattery.keyboard.png"
    "/resource:$AquariumRoot\index.html,Tank.index.html"
    "/resource:$AquariumRoot\config.js,Tank.config.js"
    "/resource:$AquariumRoot\gateway-data.js,Tank.gateway-data.js"
    "/resource:$AquariumRoot\lib\three.min.js,Tank.three.min.js"
    "/resource:$AquariumRoot\desktop\app.ico,Tank.app.ico"
)

$icon = Join-Path $root '测试\app.ico'
if (!(Test-Path $icon)) { $icon = Join-Path $root '余量观测台.ico' }
$options = '/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001'
& $compiler @options "/win32icon:$icon" "/out:$OutputPath" @references @resources @sources "$AquariumRoot\desktop\AquariumView.cs"
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = Join-Path $dist 'quota-observatory-win-x64.zip'
$temporaryZip = "$zip.tmp"
[System.IO.File]::Delete($temporaryZip)
$archive = [System.IO.Compression.ZipFile]::Open($temporaryZip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $OutputPath, '余量观测台.exe')
    foreach ($license in @('源码\WebView2-LICENSE.txt','源码\Zstandard-LICENSE.txt')) {
        $path = Join-Path $root $license
        if (Test-Path $path) { $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $path, (Split-Path $license -Leaf)) }
    }
    $files = @('Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll', 'libzstd.dll', 'README.md')
    $ui = Join-Path $root '界面'
    $files += Get-ChildItem -LiteralPath $ui -File -Recurse | ForEach-Object {
        $_.FullName.Substring($root.Length + 1).Replace('\', '/')
    }
    foreach ($file in $files) {
        $path = Join-Path $root $file
        if (Test-Path $path) { $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $path, $file) }
    }
} finally {
    $archive.Dispose()
}
Move-Item -LiteralPath $temporaryZip -Destination $zip -Force
Write-Output $zip
