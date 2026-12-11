# Copies out\version.dll into the game folder. Run build.ps1 first.
# A version.dll that is not Mycelium's is kept as version.dll.before-mycelium.
# -Uninstall removes Mycelium and puts that file back.
param([string]$GamePath = 'C:\Program Files (x86)\Steam\steamapps\common\Mycopunk', [switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

if (-not (Test-Path "$GamePath\Mycopunk.exe")) { throw "Mycopunk.exe was not found in $GamePath. Pass -GamePath." }
if (Get-Process Mycopunk -ErrorAction SilentlyContinue) { throw 'Close Mycopunk first.' }

$target = "$GamePath\version.dll"
$backup = "$GamePath\version.dll.before-mycelium"

# Our DLL carries the Mycelium payload, so its bytes contain the name.
function Test-Ours([string]$path) {
    return (Test-Path $path) -and ([IO.File]::ReadAllText($path, [Text.Encoding]::ASCII) -match 'Mycelium\.Boot')
}

if ($Uninstall) {
    if (Test-Ours $target) { Remove-Item $target; Write-Host 'Removed Mycelium.' }
    else { Write-Host 'Mycelium is not installed.' }
    if (Test-Path $backup) { Move-Item $backup $target; Write-Host 'Restored the version.dll that was there before.' }
    return
}

$built = "$root\out\version.dll"
if (-not (Test-Path $built)) { throw 'out\version.dll was not found. Run build.ps1 first.' }
if ((Test-Path $target) -and -not (Test-Ours $target)) {
    if (Test-Path $backup) { throw "Both $target and $backup exist and neither is Mycelium. Sort them out by hand first." }
    Move-Item $target $backup
    Write-Host "Kept the existing version.dll as $backup"
}
Copy-Item $built $target -Force
Copy-Item "$root\out\version.pdb" "$GamePath\version.pdb" -Force
Write-Host "Installed to $target. Start the game, then press F8. The log is $GamePath\Mycelium.log"
