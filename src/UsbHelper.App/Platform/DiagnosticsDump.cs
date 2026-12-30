using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Platform;

/// <summary>One read-only system command whose output goes into diagnostics.json, under <paramref name="Section"/>.</summary>
public sealed record DumpCommand(string Section, string Name, string File, params string[] Arguments);

/// <summary>
/// diagnostics.json (#761), saved from the settings window: the raw data of this computer, grouped in named sections, so features
/// can be built and checked from one export on Windows, macOS and Linux without running commands by hand (USB4 link speed,
/// fault reasons, system log events, power, drivers, displays, audio and video). Read-only commands, no administrator
/// rights. Layout: <c>schema_version</c>, <c>os</c>, and <c>sections</c>, an object of section name to a list of
/// <c>{name, output}</c> or <c>{name, error}</c>. A reader ignores sections it does not know and treats a missing one as
/// absent, so a new section never breaks an old export or an old reader; <c>schema_version</c> rises only when this
/// layout itself changes. Left out: serial numbers, hardware and provisioning ids, the computer's name, user names and
/// user folders. A command that fails is listed with its error, never left out silently.
/// </summary>
public static partial class DiagnosticsDump
{
    /// <summary>The layout version (see the summary).</summary>
    public const int SchemaVersion = 1;

    // Per command, counted from its start. A slow computer (security software scanning each PowerShell start, hundreds of
    // USB devices) needs far more than 30 seconds for the property queries.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(90);

    // At most this many commands at a time: nine PowerShell starts at once starve each other, and every one timed out.
    private const int AtOnce = 5;

    /// <summary>The commands of the operating system this runs on; none on an unsupported one.</summary>
    public static IReadOnlyList<DumpCommand> Commands() =>
        OperatingSystem.IsMacOS() ? MacCommands : OperatingSystem.IsWindows() ? WindowsCommands : OperatingSystem.IsLinux() ? LinuxCommands : [];

    private static DumpCommand Mac(string section, string name, string file, params string[] arguments) => new(section, name, file, arguments);

    private static DumpCommand Profiler(string section, string dataType) =>
        new(section, "system_profiler " + dataType, "/usr/sbin/system_profiler", "-json", dataType);

    private static DumpCommand Ioreg(string section, string className) =>
        new(section, "ioreg " + className, "/usr/sbin/ioreg", "-l", "-w0", "-r", "-c", className);

    private static readonly DumpCommand[] MacCommands =
    [
        Mac("system", "sw_vers", "/usr/bin/sw_vers"),
        Mac("system", "kernel", "/usr/bin/uname", "-sr"),
        Profiler("system", "SPHardwareDataType"),
        Profiler("usb", "SPUSBDataType"),
        Ioreg("usb", "IOUSBHostDevice"),
        Ioreg("usb", "IOUSBHostPort"),
        Ioreg("usb", "AppleUSBHostController"),
        Profiler("thunderbolt", "SPThunderboltDataType"),
        Ioreg("thunderbolt", "IOThunderboltPort"),
        Ioreg("thunderbolt", "IOThunderboltSwitch"),
        Profiler("power", "SPPowerDataType"),
        Mac("power", "pmset ac and battery", "/usr/bin/pmset", "-g", "batt"),
        Mac("drivers", "system extensions", "/usr/bin/systemextensionsctl", "list"),
        Profiler("displays", "SPDisplaysDataType"),
        Profiler("audio_video", "SPAudioDataType"),
        Profiler("audio_video", "SPCameraDataType"),
        Profiler("storage", "SPNVMeDataType"),
        Mac("events", "log show, usb and overcurrent, last 10 minutes", "/usr/bin/log", "show", "--last", "10m", "--style", "compact",
            "--predicate", "subsystem CONTAINS \"usb\" OR eventMessage CONTAINS[c] \"overcurrent\" OR eventMessage CONTAINS[c] \"enumerat\""),
    ];

    private static DumpCommand Shell(string section, string name, string script) => new(section, name, "/bin/sh", "-c", "exec 2>&1; " + script);

    // The named attributes of every folder in a /sys class or bus. Only these are read, so no serial number or id comes
    // along. A HID battery's folder is named after the device's serial number, so that name is not printed. A Thunderbolt
    // device_name is printed only for what can be authorized: a connected computer's is its host name.
    private static DumpCommand Attributes(string section, string name, string folder, string attributes) => Shell(section, name,
        $"for d in {folder}/*; do [ -e \"$d\" ] || continue; n=${{d##*/}}; case $n in hid*) n=hid-device;; esac; echo \"== $n\"; for a in {attributes}; do "
        + "[ $a = device_name ] && [ ! -e \"$d/authorized\" ] && continue; v=$(cat \"$d/$a\" 2>/dev/null) && echo \"$a=$v\"; done; done");

    // All without root. The kernel log is read without its time and computer name (-o cat).
    internal static readonly DumpCommand[] LinuxCommands =
    [
        Shell("system", "distribution", "cat /etc/os-release"),
        Shell("system", "kernel", "uname -srm"),
        Attributes("system", "firmware", "/sys/class/dmi", "sys_vendor product_name bios_version bios_date"),
        Shell("usb", "lsusb", "lsusb"),
        Shell("usb", "lsusb tree with drivers", "lsusb -t"),
        Attributes("usb", "USB devices", "/sys/bus/usb/devices",
            "idVendor idProduct manufacturer product speed version rx_lanes tx_lanes bDeviceClass bInterfaceClass bMaxPower removable authorized"),
        Attributes("thunderbolt", "Thunderbolt and USB4 devices", "/sys/bus/thunderbolt/devices",
            "vendor_name device_name generation rx_speed rx_lanes tx_speed tx_lanes authorized"),
        Attributes("power", "power supplies", "/sys/class/power_supply", "type status capacity online"),
        Attributes("displays", "display connectors", "/sys/class/drm", "status enabled"),
        Shell("audio_video", "sound cards", "cat /proc/asound/cards"),
        Attributes("audio_video", "cameras", "/sys/class/video4linux", "name"),
        Attributes("storage", "drives", "/sys/class/block", "removable size"),
        // Without the right to read the journal, journalctl says so and lists nothing: that is printed, not left silent.
        Shell("events", "kernel log, usb and overcurrent, last 10 minutes",
            "journalctl -k -n 1 --no-pager 2>&1 >/dev/null; journalctl -k --since=-10min -o cat --no-pager 2>/dev/null "
            + "| grep -v '^thunderbolt ' | grep -iE 'usb|over-?current|enumerat' || true"),
    ];

    private static DumpCommand Windows(string section, string name, string script) =>
        new(section, name, "powershell.exe", "-NoProfile", "-NonInteractive", "-InputFormat", "None", "-Command", "$ProgressPreference = 'SilentlyContinue'; " + script);

    private const string UsbDevices = "Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -like 'USB*' }";

    private static readonly DumpCommand[] WindowsCommands =
    [
        Windows("system", "operating system and firmware",
            "Get-CimInstance Win32_OperatingSystem | Select-Object Caption,Version,BuildNumber,OSArchitecture | ConvertTo-Json; "
            + "Get-CimInstance Win32_BIOS | Select-Object Manufacturer,SMBIOSBIOSVersion,ReleaseDate | ConvertTo-Json; "
            + "Get-CimInstance Win32_ComputerSystem | Select-Object Manufacturer,Model,SystemType | ConvertTo-Json"),
        Windows("usb", "USB devices, status and problem code", UsbDevices + " | Select-Object Class,FriendlyName,InstanceId,Status,Problem | ConvertTo-Json"),
        Windows("usb", "USB device properties",
            "$ids = @(" + UsbDevices + ").InstanceId; if ($ids) { Get-PnpDeviceProperty -InstanceId $ids | Select-Object InstanceId,KeyName,Data | ConvertTo-Json -Depth 3 }"),
        Windows("thunderbolt", "USB4 router properties (lane speed 20, lane width 21)",
            "$ids = @(Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -like 'USB4*' }).InstanceId; if ($ids) { Get-PnpDeviceProperty -InstanceId $ids | Select-Object InstanceId,KeyName,Data | ConvertTo-Json -Depth 3 }"),
        Windows("drivers", "USB drivers",
            "Get-CimInstance Win32_PnPSignedDriver -Filter \"DeviceID LIKE 'USB%'\" | Select-Object DeviceName,DriverVersion,DriverProviderName,DriverDate,InfName | ConvertTo-Json"),
        Windows("power", "USB power settings and battery", "powercfg /query SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3; Get-CimInstance Win32_Battery | Select-Object Name,BatteryStatus,EstimatedChargeRemaining | ConvertTo-Json"),
        Windows("displays", "monitors and video controllers",
            "Get-PnpDevice -PresentOnly -Class Monitor | Select-Object FriendlyName,InstanceId,Status | ConvertTo-Json; Get-CimInstance Win32_VideoController | Select-Object Name,DriverVersion,CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate | ConvertTo-Json"),
        Windows("audio_video", "audio, camera and media devices",
            "Get-PnpDevice -PresentOnly -Class AudioEndpoint,Camera,Image,MEDIA | Select-Object Class,FriendlyName,InstanceId,Status,Problem | ConvertTo-Json"),
        Windows("events", "System log, USB, disk and plug and play, last 24 hours",
            "Get-WinEvent -FilterHashtable @{LogName='System'; StartTime=(Get-Date).AddDays(-1); ProviderName='*USB*','disk','storahci','stornvme','*Kernel-PnP*','*Kernel-Power*','*UserPnp*'} -MaxEvents 200 -ErrorAction SilentlyContinue | Select-Object TimeCreated,Id,ProviderName,LevelDisplayName,Message | ConvertTo-Json"),
    ];

    /// <summary>Runs <paramref name="commands"/> with <paramref name="run"/> (it throws when a command failed) and writes the JSON.</summary>
    public static string Write(IReadOnlyList<DumpCommand> commands, Func<DumpCommand, string> run)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteNumber("schema_version", SchemaVersion);
            json.WriteString("os", System.Runtime.InteropServices.RuntimeInformation.OSDescription);
            json.WriteStartObject("sections");
            foreach (var section in commands.GroupBy(command => command.Section))
            {
                json.WriteStartArray(section.Key);
                foreach (var command in section)
                {
                    json.WriteStartObject();
                    json.WriteString("name", command.Name);
                    try
                    {
                        json.WriteString("output", Redact(run(command)));
                    }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
                    {
                        json.WriteString("error", e.Message);
                    }
                    json.WriteEndObject();
                }
                json.WriteEndArray();
            }
            json.WriteEndObject();
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>This computer's dump: every command of <see cref="Commands"/>, run for real.</summary>
    public static string Read(IProgress<double>? progress = null)
    {
        // In parallel, a few at a time: the slowest commands set the time, not the sum.
        var commands = Commands();
        using var slots = new SemaphoreSlim(AtOnce);
        var finished = 0;
        var results = commands.Select(command => Task.Run(() =>
        {
            slots.Wait();
            try
            {
                return (Output: Run(command), Error: (Exception?)null);
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
            {
                return (Output: "", Error: e);
            }
            finally
            {
                slots.Release();
                progress?.Report((double)Interlocked.Increment(ref finished) / commands.Count);
            }
        })).ToArray();
        return Write(commands, command =>
        {
            var result = results[Array.IndexOf(commands.ToArray(), command)].Result;
            return result.Error == null ? result.Output : throw new InvalidOperationException(result.Error.Message);
        });
    }

    /// <summary>
    /// Serial numbers, hardware ids and user names in folder paths out: the value of a property that names a serial or an
    /// id, and the last part of a Windows instance id, which holds the serial. The outputs are JSON as well as plain text,
    /// so a backslash may be doubled and &amp; written as \u0026 (#1181).
    /// </summary>
    public static string Redact(string text)
    {
        text = InstanceSerial().Replace(Serial().Replace(text, "$1\"<removed>\""), "$1<removed>");
        text = NamedProperty().Replace(IdProperty().Replace(text, "$1\"<removed>\""), "$1\"<removed>\"");
        text = KernelSerial().Replace(UserFolder().Replace(Ids().Replace(text, "$1\"<removed>\""), "$1<user>"), "$1<removed>");
        text = NameValue().Replace(text, match => match.Groups[1].Value + PersonalData.DeviceName(match.Groups[2].Value));
        return HardwareAddress().Replace(text, "<mac>");
    }

    // system_profiler's and ioreg's other names: "serial_num", "device_serial", "..._display-serial-number",
    // "spcamera_unique-id", "switch_uid_key", "volume_uuid", "kUSBContainerID", "IOPlatformUUID", Thunderbolt's "UID" and
    // "DROM", and the properties that carry a serial or an address inside them. "iSerialNumber" is only an index.
    [GeneratedRegex(@"((?!""iSerialNumber"")""(?:[^""\n]*(?:serial|uuid|udid|uid_key|containerid)[^""\n]*|[^""\n]*unique-?id|UID|UsbDeviceSignature|IOCalloutDevice|IODialinDevice|IOTTYDevice|IOTTYSuffix|IOMACAddress|DROM)""\s*[=:]\s*)(?:""[^""\n]*""|0x[0-9a-f]+|<[0-9a-f]+>|\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex IdProperty();

    // A Windows device property as ConvertTo-Json writes it: the name is in "KeyName", the value in "Data".
    [GeneratedRegex(@"(""KeyName"":\s*""[^""\n]*(?:serial|containerid|uniqueid|uuid)[^""\n]*"",\s*""Data"":\s*)""[^""\n]*""", RegexOptions.IgnoreCase)]
    private static partial Regex NamedProperty();

    // Names a person can give a device: system_profiler's, Windows' (also as a property's "Data") and Linux's "product=".
    [GeneratedRegex(@"(""(?:_name|device_name_key|coreaudio_device_name|FriendlyName|DeviceName)""\s*:\s*""|""KeyName"":\s*""[^""\n]*(?:FriendlyName|DeviceDesc)"",\s*""Data"":\s*""|^(?:product|device_name|name)=)([^""\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex NameValue();

    // Hardware and provisioning ids ("platform_UUID", "Hardware UUID", "provisioning_UDID").
    [GeneratedRegex(@"((?:platform_UUID|hardware[ _]UUID|provisioning_UDID|Provisioning UDID)[^=:\n]*[""']?\s*[=:]\s*)""[^""\n]*""", RegexOptions.IgnoreCase)]
    private static partial Regex Ids();

    // The Linux kernel log's "usb 1-2: SerialNumber: ABC123".
    [GeneratedRegex(@"(SerialNumber: )[^\r\n]+?(?=\\[rnt]|"",?\r?$|\r?$)", RegexOptions.Multiline)]
    private static partial Regex KernelSerial();

    // A network adapter's hardware address, as the kernel log writes it, also inside an interface name (enx...).
    [GeneratedRegex(@"\b(?:(?:[0-9a-f]{2}:){5}[0-9a-f]{2}|enx[0-9a-f]{12})\b", RegexOptions.IgnoreCase)]
    private static partial Regex HardwareAddress();

    // The user's name in a folder path: C:\Users\name, /Users/name, /home/name, JSON-escaped or not.
    [GeneratedRegex(@"((?:[A-Za-z]:\\{1,2}Users\\{1,2}|/Users/|/home/|/media/))[^\s""\\/]+", RegexOptions.IgnoreCase)]
    private static partial Regex UserFolder();

    // "Serial Number" = "..."  /  "kUSBSerialNumberString" = "..."  /  "USB Serial Number": "..."
    [GeneratedRegex(@"((?:serial[ _]?number|kUSBSerialNumberString)[^=:\n]*[""']?\s*[=:]\s*)""[^""\n]*""", RegexOptions.IgnoreCase)]
    private static partial Regex Serial();

    // USB\VID_046D&PID_C077\<serial or port id>, and USBSTOR, USBPRINT and USB4 ids: the last part of the instance id.
    // In a device path the parts are divided by '#', not '\'.
    [GeneratedRegex(@"((?:USB(?<divider>\\{1,4}|#)VID_[0-9a-f]{4}(?:&|\\u0026)PID_[0-9a-f]{4}(?:(?:&|\\u0026)(?:(?!\\u0026)[^\\#&\s"",])+)*|(?:USBSTOR|USBPRINT|USB4)(?<divider>\\{1,4}|#)(?:\\u0026|[^\\#\s"",])+)\k<divider>)(?:\\u0026|[^\\#\s"",)])+", RegexOptions.IgnoreCase)]
    private static partial Regex InstanceSerial();

    private static string Run(DumpCommand command)
    {
        var info = new ProcessStartInfo(command.File) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true }; // CreateNoWindow: no console window flashes per command.
        foreach (var argument in command.Arguments)
        {
            info.ArgumentList.Add(argument);
        }
        using var process = Process.Start(info) ?? throw new InvalidOperationException($"{command.File} did not start.");
        process.StandardInput.Close(); // Nothing to read: a command that waits for input would hang until the timeout.
        var output = process.StandardOutput.ReadToEndAsync();
        process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(Timeout))
        {
            process.Kill();
            throw new InvalidOperationException($"{command.Name} timed out.");
        }
        return output.Result;
    }
}
