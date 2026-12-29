param([Parameter(Mandatory)][string]$Installed, [Parameter(Mandatory)][string]$Portable)
# Run with PowerShell 7.6+ on Windows, with both builds in separate directories.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
function Get-StudioType($directory) {
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path "$directory/OpenDub.dll").Path))
    return $assembly.GetType("Studio", $true)
}
$flags = [Reflection.BindingFlags]'Static,NonPublic'
if ((Get-StudioType $Portable).GetMethod('SelectUpdate',$flags)) { throw 'Portable contains updater' }
$type = Get-StudioType $Installed
$select = $type.GetMethod('SelectUpdate',$flags)
$verify = $type.GetMethod('VerifyUpdate',$flags)
$stream = [IO.MemoryStream]::new([byte[]](1,2,3))
$hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream.ToArray()))
function New-ReleaseFixture($tag) {
    $name = "OpenDub-$tag-Setup.exe"
    return @{tag_name=$tag;draft=$false;prerelease=$false;assets=@(@{name=$name;state='uploaded';digest="sha256:$hash";size=3;browser_download_url="https://github.com/Vayaris/OpenDub/releases/download/$tag/$name"})}
}
function Select-Fixture($records) {
    $json = [Text.Json.JsonDocument]::Parse((ConvertTo-Json -InputObject $records -Depth 7))
    return $select.Invoke($null,@($json.RootElement))
}
$preview=New-ReleaseFixture V3
$preview.prerelease=$true
$foreign=New-ReleaseFixture V4
$foreign.assets[0].browser_download_url='https://example.org/setup.exe'
$portableAsset=New-ReleaseFixture V5
$portableAsset.assets[0].name='OpenDub-V5-Portable.exe'
$draft=New-ReleaseFixture V6
$draft.draft=$true
if (Select-Fixture @($preview,$foreign,$portableAsset,$draft,(New-ReleaseFixture V1),(New-ReleaseFixture v1.0.1),(New-ReleaseFixture v1.1.0),(New-ReleaseFixture V0.9))) { throw 'Invalid release accepted' }
$next=Select-Fixture @((New-ReleaseFixture v1.10.1),(New-ReleaseFixture V1.9))
if ($next.Item1.ToString() -ne '1.10.1') { throw 'Wrong version' }
$verify.Invoke($null,@($stream,$hash,[long]3)).GetAwaiter().GetResult()
$stream.Position=0
$stream.WriteByte(9)
$stream.Position=0
try {
    $verify.Invoke($null,@($stream,$hash,[long]3)).GetAwaiter().GetResult()
    throw 'Altered download accepted'
} catch [IO.InvalidDataException] {}
'Update checks passed'
