# Download and extract original upstream releases. Never install or copy from a personal profile.
param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
$cache=New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot 'build\upstream')
function Test-UpstreamFile([string]$Path,[string]$Digest) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf) -or (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Digest) {
        throw "SHA-256 mismatch for $Path"
    }
}
function Get-PinnedFile([string]$Name,[string]$URL,[string]$Digest) {
    $path=Join-Path $cache.FullName $Name
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
        $temp=$path+'.'+[Guid]::NewGuid().ToString('N')
        Invoke-WebRequest -UseBasicParsing -Uri $URL -OutFile $temp -TimeoutSec 300
        Test-UpstreamFile $temp $Digest
        [IO.File]::Move($temp,$path)
    }
    Test-UpstreamFile $path $Digest
    return $path
}
function Copy-PinnedFile([string]$From,[string]$To,[string]$Digest) {
    Test-UpstreamFile $From $Digest
    $out=Join-Path $Destination $To
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $out) | Out-Null
    Copy-Item -LiteralPath $From -Destination $out
    Test-UpstreamFile $out $Digest
}
$mpvName='mpv-x86_64-20261210-git-afd386480c.7z'
$qbName='qbittorrent_5.3.1_x64_setup.exe'
$mpv=Get-PinnedFile $mpvName "https://github.com/shinchiro/mpv-winbuild-cmake/releases/download/20261210/$mpvName" 'f91b579ecbbf620c7dcd4de100e5a79589fb5ea224e9d2e95c78c792d5eea63a'
$qb=Get-PinnedFile $qbName "https://github.com/qbittorrent/qBittorrent/releases/download/release-5.3.1/$qbName" '836d0f415fdf195cb861a3bc88ac603d2bf4480f78a334d512ad0e458e7c8db5'
$seven=Get-PinnedFile '7z2606-x64.exe' 'https://github.com/ip7z/7zip/releases/download/26.06/7z2606-x64.exe' '9b697f65ecc2d9b0152f5ee96d72dde522a7827690349d9307935dacf40f42ec'
$stage=New-Item -ItemType Directory -Path (Join-Path $cache.FullName ('extract-'+[Guid]::NewGuid().ToString('N')))
& "$env:WINDIR\System32\tar.exe" -xf $seven -C $stage.FullName 7z.exe 7z.dll
if ($LASTEXITCODE) {throw '7-Zip extraction failed'}
& "$($stage.FullName)\7z.exe" x $mpv "-o$($stage.FullName)\mpv" mpv.exe mpv\fonts.conf -y | Out-Null
if ($LASTEXITCODE) {throw 'mpv extraction failed'}
& "$($stage.FullName)\7z.exe" x $qb "-o$($stage.FullName)\qb" qbittorrent.exe qt.conf -y | Out-Null
if ($LASTEXITCODE) {throw 'qBittorrent extraction failed'}
Copy-PinnedFile "$($stage.FullName)\mpv\mpv.exe" 'Tools\mpv\mpv.exe' '96339A3869BDBAEB4DDE87BD38BADA73DFDD7AC36A9B8B3139A27D947E5DC1F0'
Copy-PinnedFile "$($stage.FullName)\mpv\mpv\fonts.conf" 'Tools\mpv\mpv\fonts.conf' 'CCB1A61F4B42A150CA9935C164697BD32174A848205F6BC261C22BC56ABE47A1'
Copy-PinnedFile "$($stage.FullName)\qb\qbittorrent.exe" 'Tools\qBittorrent\qbittorrent.exe' '0921F22667D3BE82164C4609CF17D9F098FCD86E510E23AB6C25D37272F767E8'
Copy-PinnedFile "$($stage.FullName)\qb\qt.conf" 'Tools\qBittorrent\qt.conf' 'FDB8FA58A6FFC14771CA2B1EF6438061A6CBA638594D76D9021B91E755D030D3'
$mpvSrc='https://raw.githubusercontent.com/mpv-player/mpv/afd386480c'
$qbSrc='https://raw.githubusercontent.com/qbittorrent/qBittorrent/release-5.3.1'
$licenses=@(
    @('GPL-3.0.txt','https://www.gnu.org/licenses/gpl-3.0.txt','3972DC9744F6499F0F9B2DBF76696F2AE7AD8AF9B23DDE66D6AF86C9DFB36986','GPL-3.0.txt'),
    @('mpv-copyright.txt',"$mpvSrc/Copyright",'BFE9EE4CCEABCB8ECBFADF208D04156F73D801E6A57369A5606BB8341E204A23','mpv-Copyright.txt'),
    @('mpv-license.txt',"$mpvSrc/LICENSE.GPL",'EDAEF632CBB643E4E7A221717A6C441A4C1A7C918E6E4D56DEBC3D8739B233F6','mpv-LICENSE.GPL.txt'),
    @('qb-copying.txt',"$qbSrc/COPYING",'E675CD856F9817474455200BA7E6F5B7CC42D6598A5EECBBBDAA0E6FD304D6B7','qBittorrent-COPYING.txt'),
    @('qBittorrent-AUTHORS.txt',"$qbSrc/AUTHORS",'964DD595787734D823E839CA7FD3B4351791BB8FFAABB8641C334AA441D12951','qBittorrent-AUTHORS.txt')
)
foreach($row in $licenses){
    $inputFile=Get-PinnedFile $row[0] $row[1] $row[2]
    Copy-PinnedFile $inputFile ('ThirdParty\'+$row[3]) $row[2]
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'THIRD_PARTY.md') -Destination (Join-Path $Destination 'ThirdParty\NOTICE.md')
