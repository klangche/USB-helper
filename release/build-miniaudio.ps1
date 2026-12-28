# Build-Miniaudio: rebuilds miniaudio.dll (the microphone and speaker tests) from source and puts it in $app over the
# one in the SoundFlow package. That one needs VCRUNTIME140.dll, which a clean Windows does not have. Here the Visual C++
# runtime is linked in statically, and the Universal CRT stays the one Windows itself updates. Every build takes the
# build machine's current compiler. The source is the commit the SoundFlow package was built from.
function Build-Miniaudio([string] $app) {
    $lock = Get-Content src/UsbHelper.App/packages.lock.json -Raw | ConvertFrom-Json
    $version = @($lock.dependencies.PSObject.Properties.Value.SoundFlow.resolved)[0]
    $packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME .nuget/packages }
    [xml] $nuspec = Get-Content (Join-Path $packages "soundflow/$version/soundflow.nuspec")
    $commit = $nuspec.package.metadata.repository.commit
    if (-not $commit) { throw "The SoundFlow $version package names no source commit." }

    $source = Join-Path ([IO.Path]::GetTempPath()) "soundflow-$commit"
    $backend = Join-Path $source Native/miniaudio-backend
    function Run([scriptblock] $step) { & $step; if ($LASTEXITCODE) { throw "Failed: $step" } }
    Remove-Item $source -Recurse -Force -ErrorAction SilentlyContinue
    Run { git init -q $source }
    Run { git -C $source fetch -q --depth 1 https://github.com/LSXPrime/SoundFlow $commit }
    Run { git -C $source checkout -q FETCH_HEAD }
    Run { git -C $source submodule update -q --init --depth 1 Native/miniaudio-backend/miniaudio }
    Run { cmake -S $backend -B "$backend/build" -A x64 -DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded `
            "-DCMAKE_SHARED_LINKER_FLAGS=/NODEFAULTLIB:libucrt.lib /DEFAULTLIB:ucrt.lib" }
    Run { cmake --build "$backend/build" --config Release }

    $dll = Join-Path $app miniaudio.dll
    Copy-Item "$backend/build/Release/miniaudio.dll" $dll -Force -ErrorAction Stop
    # The new library loads and has what the app calls.
    $library = [Runtime.InteropServices.NativeLibrary]::Load((Resolve-Path $dll).Path)
    foreach ($name in 'sf_get_devices', 'sf_free_device_infos', 'ma_context_init', 'ma_device_init', 'ma_device_start') {
        [void][Runtime.InteropServices.NativeLibrary]::GetExport($library, $name)
    }
    [Runtime.InteropServices.NativeLibrary]::Free($library)
    # No DLL of the app may need the Visual C++ runtime: an imported DLL's name is plain text in the file.
    $needs = Get-ChildItem $app -Filter *.dll |
        Select-String -Pattern '(vcruntime140(_1)?|msvcp140(_1|_2)?|concrt140)\.dll' -Encoding latin1
    if ($needs) { throw "Needs the Visual C++ runtime: $(($needs.Filename | Sort-Object -Unique) -join ', ')" }
    "miniaudio.dll built from SoundFlow $version ($commit), $((Get-Item $dll).Length) bytes"
}
