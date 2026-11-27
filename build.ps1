$ErrorActionPreference = 'Stop'

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$automation = Join-Path $framework 'WPF'
$dist = Join-Path $PSScriptRoot 'dist'
$null = New-Item -ItemType Directory -Path $dist -Force
$exe = Join-Path $dist '余量观测台.exe'
$icon = Join-Path $PSScriptRoot '测试\app.ico'
$core = Join-Path $PSScriptRoot 'Microsoft.Web.WebView2.Core.dll'
$forms = Join-Path $PSScriptRoot 'Microsoft.Web.WebView2.WinForms.dll'
$sources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '源码') -Filter '*.cs' | ForEach-Object FullName

& (Join-Path $framework 'csc.exe') /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
    "/out:$exe" "/win32icon:$icon" /r:System.Web.Extensions.dll "/r:$core" "/r:$forms" `
    "/r:$automation\UIAutomationClient.dll" "/r:$automation\UIAutomationTypes.dll" "/r:$automation\WindowsBase.dll" $sources
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = Join-Path $dist 'quota-observatory-win-x64.zip'
$temporaryZip = "$zip.tmp"
[System.IO.File]::Delete($temporaryZip)
$archive = [System.IO.Compression.ZipFile]::Open($temporaryZip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $exe, '余量观测台.exe')
    $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $PSScriptRoot '源码\WebView2-LICENSE.txt'), 'WebView2-LICENSE.txt')
    $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $PSScriptRoot '源码\Zstandard-LICENSE.txt'), 'Zstandard-LICENSE.txt')
    $files = @(
        'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll', 'libzstd.dll', 'README.md',
        '界面/app-icon.png', '界面/desktop-exit.js', '界面/index.html', '界面/lan-panel.css', '界面/lan-panel.js',
        '界面/mobile.html', '界面/net-read.js', '界面/panel.css', '界面/panel.js'
    )
    foreach ($file in $files) {
        $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $PSScriptRoot $file), $file)
    }
} finally {
    $archive.Dispose()
}
Move-Item -LiteralPath $temporaryZip -Destination $zip -Force
Write-Output $zip
