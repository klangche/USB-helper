# Copy-VcRuntime: puts Microsoft's Visual C++ runtime DLLs next to the app's native DLLs. A clean Windows does not have
# them and the .NET runtime does not bring them, so miniaudio.dll (the microphone and speaker tests) failed to load there.
# It copies whatever the DLLs in $app import, from the redistributable folder $redist (by default Visual Studio's).
function Copy-VcRuntime([string] $app, [string] $redist) {
    if (-not $redist) {
        $vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -property installationPath
        $redist = Get-Item "$vs\VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT" |
            Sort-Object { [version]$_.Parent.Parent.Name } | Select-Object -Last 1
        if (-not $redist) { throw "No Visual C++ redistributable folder under '$vs'." }
    }
    # An imported DLL's name is plain text in the file that imports it.
    $names = Get-ChildItem $app -Filter *.dll |
        Select-String -Pattern '(vcruntime140(_1)?|msvcp140(_1|_2)?|concrt140)\.dll' -AllMatches -Encoding latin1 |
        ForEach-Object { $_.Matches.Value.ToLowerInvariant() } | Sort-Object -Unique
    foreach ($name in $names) {
        Copy-Item (Join-Path $redist $name) $app -ErrorAction Stop
        "Visual C++ runtime: $name"
    }
    if (-not (Test-Path (Join-Path $app 'vcruntime140.dll'))) { throw "vcruntime140.dll is missing from $app; miniaudio.dll needs it." }
}
