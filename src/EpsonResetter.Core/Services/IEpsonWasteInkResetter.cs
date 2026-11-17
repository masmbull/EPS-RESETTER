using EpsonResetter.Core.Models;

namespace EpsonResetter.Core.Services;

/// <summary>
/// Reads waste-ink counters and resets them on Epson printers via the documented
/// EPSON-CTRL-over-SNMP protocol. All operations are explicit and read-before-write.
/// </summary>
public interface IEpsonWasteInkResetter
{
    EpsonResetDetection Detect(PrinterDevice printer);

    Task<EpsonWasteInkStatus> ReadStatusAsync(PrinterDevice printer, CancellationToken cancellationToken = default);

    Task<EpsonResetReport> ResetAsync(PrinterDevice printer, bool dryRun, CancellationToken cancellationToken = default);
}
