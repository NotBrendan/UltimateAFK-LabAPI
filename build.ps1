param(
  [string]$ManagedDir = 'C:\Users\conna\Documents\Server self host\servers\419abdce\server\SCPSL_Data\Managed'
)

$ErrorActionPreference = 'Stop'

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
  throw "csc.exe not found at $csc"
}
if (-not (Test-Path $ManagedDir)) {
  throw "Managed directory not found at $ManagedDir"
}

$outDir = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$outDll = Join-Path $outDir 'UltimateAFK.dll'

$refs = @(
  'LabApi.dll',
  'Assembly-CSharp.dll',
  'Assembly-CSharp-firstpass.dll',
  'UnityEngine.CoreModule.dll',
  'Mirror.dll',
  'YamlDotNet.dll',
  'NorthwoodLib.dll',
  'CommandSystem.Core.dll',
  'Pooling.dll',
  'netstandard.dll'
) | ForEach-Object {
  $p = Join-Path $ManagedDir $_
  if (-not (Test-Path $p)) { throw "Required reference not found: $p" }
  "/r:$p"
}

$sources = @(
  'AssemblyInfo.cs',
  'Config.cs',
  'HintBridge.cs',
  'CustomRoleBridge.cs',
  'PlayerSnapshot.cs',
  'AfkTracker.cs',
  'UltimateAfkPlugin.cs'
) | ForEach-Object { Join-Path $PSScriptRoot $_ }

$cscArgs = @(
  '/nologo',
  '/target:library',
  '/optimize+',
  "/out:$outDll",
  '/r:System.dll',
  '/r:System.Core.dll'
) + $refs + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
  throw "csc.exe failed with exit code $LASTEXITCODE"
}

$info = Get-Item $outDll
$ver = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($outDll)
Write-Host "Built $outDll ($($info.Length) bytes, FileVersion=$($ver.FileVersion))"
