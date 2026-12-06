param([string]$Destination=$PSScriptRoot)
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$airmirrorDestination=[IO.Path]::GetFullPath($Destination)
$airmirrorEngine=Join-Path $airmirrorDestination 'engine'
if(Test-Path -LiteralPath (Join-Path $airmirrorEngine 'uxplay.exe')){Write-Host 'AirPlay receiver is already installed.';return}
$airmirrorCache=Join-Path $airmirrorDestination '.receiver-download'
New-Item -ItemType Directory -Force $airmirrorCache | Out-Null
$airmirrorArchive=Join-Path $airmirrorCache 'UxPlayDesktop-win-x64-v1.2.5.zip'
$airmirrorHash='0D72DF42260319B5ED6C8186AEE4F57E703DDE8C8EDF3061675F34343E446753'
$airmirrorUrl='https://github.com/jorjanion/uxplay-desktop/releases/download/v1.2.5/UxPlayDesktop-win-x64.zip'
if(!(Test-Path -LiteralPath $airmirrorArchive)) {
 Write-Host 'Downloading the official UxPlay Desktop v1.2.5 receiver (164 MiB)...'
 [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
 Invoke-WebRequest -Uri $airmirrorUrl -OutFile $airmirrorArchive -UseBasicParsing
}
if((Get-FileHash -LiteralPath $airmirrorArchive -Algorithm SHA256).Hash -ne $airmirrorHash){throw 'Checksum mismatch. Receiver was not installed. Remove the downloaded archive and retry.'}
Write-Host 'Checksum verified. Extracting receiver...'
$airmirrorUnpacked=Join-Path $airmirrorCache 'unpacked'
Expand-Archive -LiteralPath $airmirrorArchive -DestinationPath $airmirrorUnpacked -Force
if(!(Test-Path -LiteralPath (Join-Path $airmirrorUnpacked 'uxplay.exe'))){throw 'The official archive does not contain the expected uxplay.exe.'}
New-Item -ItemType Directory -Force $airmirrorEngine | Out-Null
Get-ChildItem -LiteralPath $airmirrorUnpacked -Force | Copy-Item -Destination $airmirrorEngine -Recurse -Force
Write-Host 'AirPlay receiver installed. Start AirMirror.exe.' -ForegroundColor Green
