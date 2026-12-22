param([switch]$Run)
$ErrorActionPreference = 'Stop'
$dest = $PSScriptRoot
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$quorumSrc = Join-Path $dest "..\quorum-src\QuorumAPIsource\Class1.cs"
$quorumDll = Join-Path $dest "QuorumAPI.dll"

Write-Host "[1/2] Compiling QuorumAPI.dll..." -ForegroundColor Cyan
& $csc /nologo /target:library /platform:x64 "/out:$quorumDll" /optimize+ /reference:System.dll,System.Core.dll $quorumSrc
if ($LASTEXITCODE -ne 0) { throw "QuorumAPI build failed" }

Write-Host "[2/2] Compiling CalciumExecutor.exe..." -ForegroundColor Cyan
$src = Join-Path $dest "CalciumApp.cs"
$out = Join-Path $dest "CalciumExecutor.exe"
$refs = @(
  (Join-Path $dest "Microsoft.Web.WebView2.Core.dll"),
  (Join-Path $dest "Microsoft.Web.WebView2.WinForms.dll"),
  $quorumDll,
  "System.dll","System.Core.dll","System.Drawing.dll","System.Windows.Forms.dll","System.Web.Extensions.dll","System.Net.dll"
) -join ","
& $csc /nologo /target:winexe /platform:x64 "/out:$out" "/reference:$refs" /optimize+ $src
if ($LASTEXITCODE -ne 0) { throw "CalciumExecutor build failed" }

Write-Host "Build OK -> $out" -ForegroundColor Green
if ($Run) { Start-Process $out }
