# Build-Msix (#718): packs the layout folder into an unsigned MSIX for the Microsoft Store, with installer/AppxManifest.xml
# and the logos in installer/msix/. The Store signs it on submission. $version is major.minor.build, as
# release/msi-version.sh prints it; MSIX adds a fourth part, which the Store requires to be 0.
function Build-Msix([string] $version, [string] $output) {
    $root = "$env:RUNNER_TEMP\msix-root"
    Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
    Copy-Item layout $root -Recurse
    Copy-Item installer/msix "$root\msix" -Recurse
    (Get-Content installer/AppxManifest.xml -Raw).Replace('{Version}', "$version.0") | Set-Content -NoNewline -Encoding utf8 "$root\AppxManifest.xml"
    # makeappx from the newest Windows SDK on the machine.
    $makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" | Sort-Object FullName | Select-Object -Last 1
    if (-not $makeappx) { throw "No makeappx.exe in the Windows SDK." }
    & $makeappx.FullName pack /d $root /p $output /o
    if ($LASTEXITCODE) { throw "makeappx pack failed." }
}
