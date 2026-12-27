# Build-Msix (#718): packs the layout folder into an unsigned MSIX for the Microsoft Store, with installer/AppxManifest.xml
# and the logos in installer/msix/ (indexed in resources.pri). The Store signs it on submission. $version is major.minor.build, as
# release/msi-version.sh prints it; MSIX adds a fourth part, which the Store requires to be 0.
function Build-Msix([string] $version, [string] $output) {
    $root = "$env:RUNNER_TEMP\msix-root"
    Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
    Copy-Item layout $root -Recurse
    Copy-Item installer/msix "$root\msix" -Recurse
    (Get-Content installer/AppxManifest.xml -Raw).Replace('{Version}', "$version.0") | Set-Content -NoNewline -Encoding utf8 "$root\AppxManifest.xml"
    # makeappx and makepri from the newest Windows SDK on the machine.
    $makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" | Sort-Object FullName | Select-Object -Last 1
    if (-not $makeappx) { throw "No makeappx.exe in the Windows SDK." }
    # resources.pri lists the logo sizes, so Windows finds the "unplated" ones. <packaging> would split it into several files.
    # Only the logos are indexed (from a folder of their own), so nothing of the app itself ends up in it.
    $logos = "$env:RUNNER_TEMP\msix-logos"
    Remove-Item $logos -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory $logos | Out-Null
    Copy-Item installer/msix "$logos\msix" -Recurse
    $makepri = Join-Path $makeappx.DirectoryName makepri.exe
    $config = "$env:RUNNER_TEMP\priconfig.xml"
    & $makepri createconfig /cf $config /dq en-us /o
    if ($LASTEXITCODE) { throw "makepri createconfig failed." }
    $xml = [xml](Get-Content $config -Raw)
    $packaging = $xml.resources.packaging
    if ($packaging) { [void]$xml.resources.RemoveChild($packaging) }
    $xml.Save($config)
    & $makepri new /pr $logos /cf $config /mn "$root\AppxManifest.xml" /of "$root\resources.pri" /o
    if ($LASTEXITCODE) { throw "makepri new failed." }
    & $makeappx.FullName pack /d $root /p $output /o
    if ($LASTEXITCODE) { throw "makeappx pack failed." }
}
