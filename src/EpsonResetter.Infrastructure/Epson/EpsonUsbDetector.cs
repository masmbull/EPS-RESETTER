using System.Management;

namespace EpsonResetter.Infrastructure.Epson;

/// <summary>A detected Epson USB printer and the transports it can use.</summary>
public sealed class EpsonUsbPrinter
{
    public string Name { get; init; } = string.Empty;

    public string VendorId { get; init; } = string.Empty;

    public string ProductId { get; init; } = string.Empty;

    public int? InterfaceNumber { get; init; }

    public string DevicePath { get; init; } = string.Empty;

    public string DriverName { get; init; } = string.Empty;

    public string Service { get; init; } = string.Empty;

    public string ClassGuid { get; init; } = string.Empty;

    /// <summary>WinUSB / libusbK / libusb-win32 / libusb-1.0 — required for the Zadig route.</summary>
    public bool HasWinUsb => DriverName.Contains("WinUSB", StringComparison.OrdinalIgnoreCase)
        || DriverName.Contains("libusb", StringComparison.OrdinalIgnoreCase)
        || Service.Contains("WinUSB", StringComparison.OrdinalIgnoreCase)
        || Service.Contains("libusb", StringComparison.OrdinalIgnoreCase);

    public bool HasUsbPrint => Service.Equals("usbprint", StringComparison.OrdinalIgnoreCase)
        || DriverName.Contains("USBPRINT", StringComparison.OrdinalIgnoreCase);

    public bool IsLegacyMtp => DriverName.Contains("WPD", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when Cara 1 (WinUSB/Zadig) might work — needs the driver from Zadig.</summary>
    public bool Cara1Ready => HasWinUsb;

    /// <summary>True when Cara 2 (native USBPRINT, no Zadig) can be used — USBPRINT is bound.</summary>
    public bool Cara2Ready => HasUsbPrint;
}

public sealed class EpsonUsbDetector
{
    private static readonly Guid UsbPrintInterfaceGuid = new("a5a9a2d9-25b7-4c3d-92c6-a92721f7bb18");

    /// <summary>Enumerates Epson USB devices and reports the drivers bound to each interface.</summary>
    public IReadOnlyList<EpsonUsbPrinter> DetectUsbPrinters()
    {
        var devices = new List<EpsonUsbPrinter>();

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DeviceID, Service, DriverName, ClassGuid, Manufacturer FROM Win32_PnPEntity");

            foreach (ManagementObject obj in searcher.Get())
            {
                var deviceId = obj["DeviceID"] as string ?? string.Empty;
                var name = obj["Name"] as string ?? string.Empty;
                var manufacturer = obj["Manufacturer"] as string ?? string.Empty;
                var service = obj["Service"] as string ?? string.Empty;
                var driverName = obj["DriverName"] as string ?? string.Empty;
                var classGuid = obj["ClassGuid"] as string ?? string.Empty;

                if (!deviceId.Contains("VID_04B8", StringComparison.OrdinalIgnoreCase)
                    && !name.Contains("EPSON", StringComparison.OrdinalIgnoreCase)
                    && !manufacturer.Contains("EPSON", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var vid = Between(deviceId, "VID_", "&") ?? Between(deviceId, "VID_", "\\") ?? string.Empty;
                var pid = Between(deviceId, "PID_", "&") ?? Between(deviceId, "PID_", "\\") ?? string.Empty;
                var mi = Between(deviceId, "MI_", "&") ?? Between(deviceId, "MI_", "\\");

                int? interfaceNumber = null;
                if (int.TryParse(mi, System.Globalization.NumberStyles.HexNumber, null, out var parsed))
                {
                    interfaceNumber = parsed;
                }

                devices.Add(new EpsonUsbPrinter
                {
                    Name = name,
                    VendorId = vid,
                    ProductId = pid,
                    InterfaceNumber = interfaceNumber,
                    DevicePath = deviceId,
                    DriverName = driverName,
                    Service = service,
                    ClassGuid = classGuid
                });
            }

            // Sort: interface 01 first (usually the EPSON Utility vendor interface)
            devices.Sort((a, b) => Nullable.Compare(a.InterfaceNumber, b.InterfaceNumber));
        }
        catch (Exception exception)
        {
            Serilog.Log.Warning(exception, "USB detection failed.");
        }

        return devices;
    }

    private static string? Between(string text, string start, string end)
    {
        var from = text.IndexOf(start, StringComparison.OrdinalIgnoreCase);
        if (from < 0)
        {
            return null;
        }

        from += start.Length;
        var to = text.IndexOf(end, from, StringComparison.OrdinalIgnoreCase);
        if (to < 0)
        {
            to = text.Length;
        }

        return to <= from ? null : text[from..to];
    }
}
