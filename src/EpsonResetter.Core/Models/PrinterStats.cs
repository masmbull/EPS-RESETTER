namespace EpsonResetter.Core.Models;

public sealed class MarkerSupply
{
    public string Name { get; set; } = string.Empty;

    public int Level { get; set; } = -2;

    public int Max { get; set; } = -2;

    /// <summary>Percent full (0-100), or -1 when the printer reports the level but not the capacity.</summary>
    public int Percent { get; set; }

    public static int ComputePercent(int level, int max)
    {
        if (max <= 0 || level < 0)
        {
            return -1;
        }

        var percent = (int)Math.Round(level * 100.0 / max, MidpointRounding.AwayFromZero);
        return Math.Clamp(percent, 0, 100);
    }
}

public sealed class PrinterStats
{
    public int? DeviceStatus { get; set; }

    public int? PrinterStatus { get; set; }

    public string? DetectedErrors { get; set; }

    public long? UptimeSeconds { get; set; }

    public string? MacAddress { get; set; }

    public long? TotalPages { get; set; }

    public List<MarkerSupply> Supplies { get; set; } = new();

    public DateTime ReadUtc { get; set; } = DateTime.UtcNow;

    public static string DescribeDeviceStatus(int? status) => status switch
    {
        2 => "Running",
        3 => "Warning",
        4 => "Testing",
        5 => "Down",
        1 or _ => "Unknown"
    };

    public static string DescribePrinterStatus(int? status) => status switch
    {
        1 => "Other",
        2 => "Unknown",
        3 => "Idle",
        4 => "Printing",
        5 => "Warming up",
        _ => "Not reported"
    };

    public static string? DecodeErrorFlags(ReadOnlySpan<byte> bits)
    {
        if (bits.Length == 0)
        {
            return null;
        }

        string[] names =
        {
            "low paper", "out of paper", "low toner", "no toner", "cover open",
            "paper jammed", "offline", "service requested", "input tray missing",
            "output tray missing", "marker supply missing", "output nearly full",
            "output full", "input tray empty", "maintenance overdue"
        };

        var found = new List<string>();
        var limit = Math.Min(bits.Length * 8, names.Length);

        for (var i = 0; i < limit; i++)
        {
            var byteIndex = i / 8;
            var bitIndex = 7 - (i % 8);
            if ((bits[byteIndex] & (1 << bitIndex)) != 0)
            {
                found.Add(names[i]);
            }
        }

        return found.Count == 0 ? null : string.Join(", ", found);
    }
}
