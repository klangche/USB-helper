# AudioSpike

A test tool for the audio library spike (#605). It is never shipped.

It plays the AV audio test tone on one device, records it on another, and prints what `AudioAnalysis` finds. It uses SoundFlow (miniaudio): WASAPI on Windows, Core Audio on macOS.

## Run

You need the .NET 10 SDK, plus a USB headset or a USB audio interface with a cable from its output to its input. For a headset, hold the earcup against the mic.

1. List the devices:

   ```bash
   dotnet run --project tools/AudioSpike
   ```

2. Run the test with the output and input numbers from that list (for example output 1, input 2):

   ```bash
   dotnet run --project tools/AudioSpike -- 1 2
   ```

   On macOS, the first run asks to let your terminal use the microphone. If you miss it or say no, the tool only records silence and prints "Test signal not found": allow the terminal in System Settings > Privacy & Security > Microphone, then run again. This covers the terminal only; the app's own microphone prompt is still to do.

   Optional: seconds (default 10) and sample rate (default 48000), for example `-- 1 2 60 44100`.

3. Optional: check that a fault shows. On macOS or Linux:

   ```bash
   SPIKE_GLITCH=1 dotnet run --project tools/AudioSpike -- 1 2
   ```

   On Windows PowerShell:

   ```powershell
   $env:SPIKE_GLITCH=1; dotnet run --project tools/AudioSpike -- 1 2; Remove-Item Env:SPIKE_GLITCH
   ```

   It drops 10 ms of the tone at 3 s, which should show as one click. The run must be longer than 3 s.

Post the printed lines on #605.
