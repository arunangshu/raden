# Builds dist\Raden-Setup-<version>.exe.
# Needs the .NET 8 SDK, Inno Setup 6.7 or newer, and the Miku model (see README.md), which goes into the app as one packed file.
param([string]$Version, [switch]$Quick)   # the version is the one in Raden.csproj, unless another one is given; Quick does not compress, for tests
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot; $app = "$root\dist\app"
if (-not $Version) { $Version = ([xml](Get-Content "$root\Raden.csproj")).SelectSingleNode('//Version').InnerText }
if (-not (Test-Path "$root\assets\miku\miku.pmx")) { throw "The Miku model is missing: assets\miku\miku.pmx. See README.md." }
$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 is missing: winget install JRSoftware.InnoSetup' }

if (Test-Path $app) { Remove-Item $app -Recurse -Force }
dotnet publish "$root\Raden.csproj" -c Release --self-contained true -p:Version=$Version -p:DebugType=none --artifacts-path "$root\dist\build" -o $app -v q -nologo   # its own folder, so a running copy of Raden is not in the way
if ($LASTEXITCODE) { throw 'dotnet publish failed' }

# the model: one packed file instead of loose, reusable files
$p = Start-Process "$app\Raden.exe" -ArgumentList '--pack-model', "`"$app\assets\miku.dat`"" -Wait -PassThru
if ($p.ExitCode -or -not (Test-Path "$app\assets\miku.dat")) { throw 'packing the model failed' }
Copy-Item "$app\assets\miku\Read_Me.txt" "$app\assets\miku-terms.txt"
Remove-Item "$app\assets\miku" -Recurse -Force

# the Visual C++ runtime that ONNX Runtime needs, next to the app, so that nothing else has to be installed
$crt = Get-ChildItem "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2022\*\VC\Redist\MSVC\*\x64\Microsoft.VC143.CRT", "$env:ProgramFiles\Microsoft Visual Studio\2022\*\VC\Redist\MSVC\*\x64\Microsoft.VC143.CRT" -Directory -ErrorAction SilentlyContinue | Sort-Object FullName | Select-Object -Last 1
if (-not $crt) { throw 'The Visual C++ 2022 redistributable files are missing (part of Visual Studio Build Tools 2022).' }
'msvcp140.dll', 'msvcp140_1.dll', 'vcruntime140.dll', 'vcruntime140_1.dll' | ForEach-Object { Copy-Item "$($crt.FullName)\$_" $app }

# licences
New-Item "$app\licenses" -ItemType Directory | Out-Null
Copy-Item "$root\THIRD-PARTY-NOTICES.txt" $app
$nuget = "$env:USERPROFILE\.nuget\packages"; $ort = Get-ChildItem "$nuget\microsoft.ml.onnxruntime.directml\*\ThirdPartyNotices.txt" | Select-Object -Last 1; $dml = Get-ChildItem "$nuget\microsoft.ai.directml\*\LICENSE.txt" | Select-Object -Last 1
if (-not $ort -or -not $dml) { throw 'The licences of ONNX Runtime or DirectML are missing in the NuGet folder.' }
Copy-Item $ort.FullName "$app\licenses\onnxruntime-notices.txt"; Copy-Item $dml.FullName "$app\licenses\directml-license.txt"; Copy-Item "$($dml.DirectoryName)\ThirdPartyNotices.txt" "$app\licenses\directml-notices.txt"
Copy-Item "$env:ProgramFiles\dotnet\LICENSE.txt" "$app\licenses\dotnet-license.txt"; Copy-Item "$env:ProgramFiles\dotnet\ThirdPartyNotices.txt" "$app\licenses\dotnet-notices.txt"

$more = @(); if ($Quick) { $more += '/DQuick' }
& $iscc "/DVersion=$Version" @more /Qp "$PSScriptRoot\raden.iss"
if ($LASTEXITCODE) { throw 'Inno Setup failed' }
Get-Item "$root\dist\Raden-Setup-$Version.exe" | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB) } }
