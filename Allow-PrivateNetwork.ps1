$ErrorActionPreference = 'Stop'
try {
    $airmirrorExe = Join-Path $PSScriptRoot 'engine\uxplay.exe'
    if (!(Test-Path -LiteralPath $airmirrorExe -PathType Leaf)) { throw 'Receiver not found' }
    $airmirrorSha = [System.Security.Cryptography.SHA256]::Create()
    try { $airmirrorHash = [BitConverter]::ToString($airmirrorSha.ComputeHash([Text.Encoding]::UTF8.GetBytes($airmirrorExe))).Replace('-','').Substring(0,8) } finally { $airmirrorSha.Dispose() }
    foreach ($airmirrorProtocol in @('TCP','UDP')) {
        $airmirrorRule = "AirMirror-Private-$airmirrorProtocol-$airmirrorHash"
        if (!(Get-NetFirewallRule -Name $airmirrorRule -ErrorAction SilentlyContinue)) {
            New-NetFirewallRule -Name $airmirrorRule -DisplayName "AirMirror private LAN ($airmirrorProtocol)" -Direction Inbound -Action Allow -Program $airmirrorExe -Protocol $airmirrorProtocol -Profile Private -RemoteAddress LocalSubnet | Out-Null
        }
    }
    exit 0
} catch {
    $_ | Out-File (Join-Path $PSScriptRoot 'data\firewall-error.txt') -Encoding utf8
    exit 1
}
