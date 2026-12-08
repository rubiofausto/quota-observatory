param([string]$Executable)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$Executable){$Executable=Join-Path $root 'dist\余量观测台.exe'}
$Executable=(Resolve-Path -LiteralPath $Executable).Path
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$temp=Join-Path ([IO.Path]::GetTempPath()) ('quota-regression-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temp)
try {
    $test=Join-Path $temp 'QuotaRulesRegression.exe'
    $src=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'QuotaRulesRegression.cs'))
    $src=$src.Replace('if(!result)throw new Exception(message);','if(!result){ System.Console.WriteLine("FAIL: "+message); System.Environment.Exit(2); }')
    $patched=Join-Path $temp 'QuotaRulesRegression.cs'
    [IO.File]::WriteAllText($patched,$src)
    & $compiler /nologo /codepage:65001 /platform:x64 "/out:$test" $patched
    if($LASTEXITCODE -ne 0){throw '余量回归测试编译失败'}
    & $test $Executable $temp
    if($LASTEXITCODE -ne 0){throw '余量账号和缓存回归失败'}
    & node (Join-Path $PSScriptRoot 'QuotaUiRegression.cjs')
    if($LASTEXITCODE -ne 0){throw '余量界面回归失败'}
} finally {
    Get-ChildItem -LiteralPath $temp -File -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}
