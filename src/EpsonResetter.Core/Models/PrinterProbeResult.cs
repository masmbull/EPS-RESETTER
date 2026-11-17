namespace EpsonResetter.Core.Models;

/// <summary>Result of an on-demand probe of a printer: Web Admin reachability plus SNMP-readable identity.</summary>
public sealed class PrinterProbeResult
{
    public long Id { get; set; }

    public string PrinterId { get; set; } = string.Empty;

    public string PrinterName { get; set; } = string.Empty;

    public string? Address { get; set; }

    /// <summary>True when a Web Admin page answered, false when probes failed, null when never probed (or unsupported).</summary>
    public bool? WebAdminAvailable { get; set; }

    public string? WebAdminUrl { get; set; }

    public string? SerialNumber { get; set; }

    public string? SysDescription { get; set; }

    public string? SnmpStatus { get; set; }

    public string? Error { get; set; }

    public PrinterStats? Stats { get; set; }

    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}
