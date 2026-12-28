using System.Runtime.InteropServices;
using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Linux;

/// <summary>
/// Reads the manufacturer and model from the firmware values in sysfs and the processor from <c>/proc/cpuinfo</c>.
/// No serial number (which would need root) and no administrator rights.
/// </summary>
public static class LinuxComputerIdentity
{
    public static ComputerIdentity Read() => Read("/sys", "/proc/cpuinfo", RuntimeInformation.OSArchitecture, Environment.MachineName);

    internal static ComputerIdentity Read(string sys, string cpuInfo, Architecture architecture, string? machineName)
    {
        var processor = Lines(cpuInfo);
        var dmi = Path.Combine(sys, "class", "dmi", "id");
        return new ComputerIdentity(
            Value(Path.Combine(dmi, "sys_vendor")),
            Value(Path.Combine(dmi, "product_name")),
            Field(processor, "model name"), // ARM kernels list none
            PlatformFor(architecture, Field(processor, "vendor_id")),
            machineName);
    }

    // The same rule as on Windows: null when no platform profile fits (no guessing).
    private static string? PlatformFor(Architecture architecture, string? processorVendor) => architecture switch
    {
        Architecture.Arm64 => "linux-arm",
        Architecture.X64 when processorVendor == "GenuineIntel" => "linux-intel",
        Architecture.X64 when processorVendor == "AuthenticAMD" => "linux-amd",
        _ => null,
    };

    // "model name\t: AMD Ryzen 7 ..." (the same for every core, so the first is read).
    private static string? Field(string[] lines, string name) =>
        lines.Select(line => line.Split(':', 2))
            .Where(parts => parts.Length == 2 && parts[0].Trim() == name)
            .Select(parts => parts[1].Trim())
            .FirstOrDefault(value => value.Length > 0);

    private static string? Value(string file) => Lines(file).FirstOrDefault()?.Trim() is { Length: > 0 } value ? value : null;

    private static string[] Lines(string file)
    {
        try
        {
            return File.ReadAllLines(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
