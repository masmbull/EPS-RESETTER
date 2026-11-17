namespace EpsonResetter.Core.Models;

public sealed class EpsonResetDetection
{
    public string PrinterName { get; set; } = string.Empty;

    public string SysDescription { get; set; } = string.Empty;

    public bool Supported { get; set; }

    public string ProfileName { get; set; } = string.Empty;

    public string? UnsupportedReason { get; set; }
}

public sealed class EpsonWasteInkStatus
{
    public string ModelName { get; set; } = string.Empty;

    public bool Supported { get; set; }

    public string? SerialNumber { get; set; }

    public double? MainWastePercent { get; set; }

    public double? BorderlessWastePercent { get; set; }

    public string? RawCounterHex { get; set; }

    public string? Error { get; set; }
}

public sealed class EpsonResetReport
{
    public bool Success { get; set; }

    public string? Error { get; set; }

    public int BytesWritten { get; set; }

    public int BytesChanged { get; set; }

    public IReadOnlyList<string> Log { get; set; } = Array.Empty<string>();

    public bool DryRun { get; set; }
}
