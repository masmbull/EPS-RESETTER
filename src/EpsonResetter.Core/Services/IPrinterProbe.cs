using EpsonResetter.Core.Models;

namespace EpsonResetter.Core.Services;

/// <summary>Reads identity and availability information from a network printer (SNMP and Web Admin probing).</summary>
public interface IPrinterProbe
{
    Task<PrinterProbeResult> ProbeAsync(PrinterDevice printer, CancellationToken cancellationToken = default);
}

public interface IProbeStore
{
    Task UpsertAsync(PrinterProbeResult result, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PrinterProbeResult>> ListAsync(CancellationToken cancellationToken = default);
}
