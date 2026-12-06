param([string]$OutputDirectory=(Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference='Stop'
$airmirrorOutput=[IO.Path]::GetFullPath($OutputDirectory)
$airmirrorStage=Join-Path $airmirrorOutput ('.build-'+[Guid]::NewGuid().ToString('N'))
$airmirrorApp=Join-Path $airmirrorStage 'AirMirror'
dotnet publish (Join-Path $PSScriptRoot 'source\AirMirror.csproj') -c Release -r win-x64 --self-contained true -o $airmirrorApp -p:NuGetAudit=false
if($LASTEXITCODE -ne 0){throw 'Application build failed.'}
foreach($airmirrorFile in @('LICENSE','README.md','Allow-PrivateNetwork.ps1','Install-Receiver.cmd')){Copy-Item (Join-Path $PSScriptRoot $airmirrorFile) $airmirrorApp -Force}
Copy-Item (Join-Path $PSScriptRoot 'scripts\Setup-Receiver.ps1') $airmirrorApp -Force
New-Item -ItemType Directory -Force (Join-Path $airmirrorApp 'licenses') | Out-Null
Get-ChildItem (Join-Path $PSScriptRoot 'licenses') -File | Copy-Item -Destination (Join-Path $airmirrorApp 'licenses') -Force
$airmirrorZip=Join-Path $airmirrorOutput 'AirMirror-windows-x64.zip'
Compress-Archive -Path $airmirrorApp -DestinationPath $airmirrorZip -Force
$airmirrorDigest=(Get-FileHash -LiteralPath $airmirrorZip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $airmirrorOutput 'SHA256SUMS.txt'),"$airmirrorDigest  AirMirror-windows-x64.zip"+[Environment]::NewLine)
$airmirrorFinal=Join-Path $airmirrorOutput 'AirMirror'
New-Item -ItemType Directory -Force $airmirrorFinal | Out-Null
Get-ChildItem -LiteralPath $airmirrorApp -Force | Copy-Item -Destination $airmirrorFinal -Recurse -Force
Write-Host "Ready: $airmirrorZip" -ForegroundColor Green
