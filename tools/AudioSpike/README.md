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

   Optional: seconds (default 10) and sample rate (default 48000), for example `-- 1 2 60 44100`.

3. Optional: check that a fault shows. On macOS or Linux:

   ```bash
   SPIKE_GLITCH=1 dotnet run --project tools/AudioSpike -- 1 2
   ```

   On Windows PowerShell:

   ```powershell
   $env:SPIKE_GLITCH=1; dotnet run --project tools/AudioSpike -- 1 2
   ```

   It drops 10 ms of the tone at 3 s, which should show as one click.

Post the printed lines on #605.
