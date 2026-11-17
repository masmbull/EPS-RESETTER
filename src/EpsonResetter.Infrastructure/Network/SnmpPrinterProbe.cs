using System.Net.Http;
using EpsonResetter.Core.Models;
using EpsonResetter.Core.Services;
using EpsonResetter.Core.WebAdmin;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;

namespace EpsonResetter.Infrastructure.Network;

/// <summary>
/// Probes a printer over the network: Web Admin reachability (HTTP/HTTPS probe of candidate URLs)
/// and SNMP read of identity facts (sysDescr, sysName, prtGeneralSerialNumber).
/// Read-only; never changes printer state.
/// </summary>
public sealed class SnmpPrinterProbe : IPrinterProbe
{
    private static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(2.5);
    private const int SnmpTimeoutMs = 2000;

    // sysDescr.0, sysName.0, prtGeneralSerialNumber.1 (Printer-MIB)
    private static readonly string[] IdentityOids =
    {
        "1.3.6.1.2.1.1.1.0",
        "1.3.6.1.2.1.1.5.0",
        "1.3.6.1.2.1.43.5.1.1.17.1"
    };

    private readonly WebAdminAddressResolver _resolver;
    private readonly HttpClient _http;

    public SnmpPrinterProbe(WebAdminAddressResolver resolver)
    {
        _resolver = resolver;
        _http = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 3,
            // Probing only checks that an admin page answers; credentials never leave the machine.
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true
        })
        {
            Timeout = HttpTimeout
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("EpsonResetter/1.0");
    }

    public async Task<PrinterProbeResult> ProbeAsync(PrinterDevice printer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(printer);

        var result = new PrinterProbeResult
        {
            PrinterId = printer.Id,
            PrinterName = printer.Name,
            UpdatedUtc = DateTime.UtcNow
        };

        var address = WebAdminAddressResolver.ExtractAddress(printer.IpAddress)
            ?? WebAdminAddressResolver.ExtractAddress(printer.PortName);
        result.Address = address;

        if (address is null)
        {
            result.WebAdminAvailable = null;
            result.SnmpStatus = "skipped";
            result.Error = "No network address known for this printer.";
            return result;
        }

        var webTask = ProbeWebAdminAsync(printer, cancellationToken);
        var snmpTask = ProbeSnmpAsync(address, cancellationToken);
        await Task.WhenAll(webTask, snmpTask).ConfigureAwait(false);

        (result.WebAdminAvailable, result.WebAdminUrl) = webTask.Result;
        (result.SysDescription, result.SerialNumber, result.SnmpStatus, result.Error) = snmpTask.Result;

        return result;
    }

    private async Task<(bool? available, string? url)> ProbeWebAdminAsync(PrinterDevice printer, CancellationToken cancellationToken)
    {
        var resolution = _resolver.Resolve(printer);
        if (resolution.Candidates.Count == 0)
        {
            return (null, null);
        }

        foreach (var candidate in resolution.Candidates)
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, candidate.Url);
            request.Headers.TryAddWithoutValidation("User-Agent", "EpsonResetter/1.0");

            try
            {
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                // Any answer (including 401/403/405) means an admin page is listening.
                var reachable = (int)response.StatusCode < 500;
                return (reachable, reachable ? candidate.Url : null);
            }
            catch (HttpRequestException)
            {
                // Try the next candidate.
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Timeout: try the next candidate.
            }
        }

        return (false, null);
    }

    private static Task<(string? descr, string? serial, string? status, string? error)> ProbeSnmpAsync(
        string address,
        CancellationToken cancellationToken) =>
        Task.Run(() => SnmpRead(address, cancellationToken), cancellationToken);

    private static (string? descr, string? serial, string? status, string? error) SnmpRead(
        string address,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            if (!System.Net.IPAddress.TryParse(address, out var endpointAddress))
            {
                return (null, null, "skipped", "Invalid address.");
            }

            var variables = IdentityOids
                .Select(oid => new Variable(new ObjectIdentifier(oid)))
                .ToList();

            var response = Messenger.Get(
                VersionCode.V2,
                new System.Net.IPEndPoint(endpointAddress, 161),
                new OctetString("public"),
                variables,
                SnmpTimeoutMs);

            string? descr = null;
            string? serial = null;
            var answered = 0;

            foreach (var variable in response)
            {
                if (variable.Data is NoSuchObject or EndOfMibView or NoSuchInstance)
                {
                    continue;
                }

                var value = variable.Data?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                answered++;
                switch (variable.Id.ToString())
                {
                    case "1.3.6.1.2.1.1.1.0":
                        descr = value;
                        break;
                    case "1.3.6.1.2.1.43.5.1.1.17.1":
                        serial = value;
                        break;
                }
            }

            return answered > 0
                ? (descr, serial, "ok", null)
                : (null, null, "unsupported", "Printer did not answer any identity OID (SNMP may be disabled).");
        }
        catch (ErrorException)
        {
            return (null, null, "unreachable", "SNMP request failed (wrong community string or filtered UDP/161).");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return (null, null, "unreachable", exception.Message);
        }
    }
}
