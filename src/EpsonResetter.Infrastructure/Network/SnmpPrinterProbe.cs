using System.Net.Http;
using EpsonResetter.Core.Models;
using EpsonResetter.Core.Services;
using EpsonResetter.Core.WebAdmin;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Serilog;

namespace EpsonResetter.Infrastructure.Network;

/// <summary>
/// Reads, all of it read-only:
///   - Web Admin availability (HTTP/HTTPS HEAD on candidate URLs);
///   - identity facts via SNMP (sysDescr, sysName, prtGeneralSerialNumber);
///   - live status via SNMP (hrPrinterStatus, hrDeviceStatus, hrPrinterDetectedErrorState,
///     sysUpTime, IF-MIB MAC address, prtMarkerLifeCount, prtMarkerSupplies table).
/// Nothing is written back to the printer.
/// </summary>
public sealed class SnmpPrinterProbe : IPrinterProbe
{
    private static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(2.5);
    private const int SnmpTimeoutMs = 2000;

    private static readonly string[] IdentityOids =
    {
        "1.3.6.1.2.1.1.1.0",
        "1.3.6.1.2.1.1.5.0",
        "1.3.6.1.2.1.43.5.1.1.17.1"
    };

    private const string SysUpTimeOid = "1.3.6.1.2.1.1.3.0";
    private const string HrPrinterStatusOid = "1.3.6.1.2.1.25.3.5.1.1.1";
    private const string HrPrinterErrorStateOid = "1.3.6.1.2.1.25.3.5.1.2.1";
    private const string HrDeviceStatusOid = "1.3.6.1.2.1.25.3.2.1.5";
    private const string IfPhysAddressOid = "1.3.6.1.2.1.2.2.1.6";
    private const string MarkerPageCountOid = "1.3.6.1.2.1.43.10.2.1.4";
    private const string SuppliesDescriptionOid = "1.3.6.1.2.1.43.11.1.1.6";
    private const string SuppliesMaxCapacityOid = "1.3.6.1.2.1.43.11.1.1.8";
    private const string SuppliesLevelOid = "1.3.6.1.2.1.43.11.1.1.9";

    private readonly WebAdminAddressResolver _resolver;
    private readonly HttpClient _http;

    public SnmpPrinterProbe(WebAdminAddressResolver resolver)
    {
        _resolver = resolver;
        _http = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 3,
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
        var identityTask = ProbeSnmpAsync(address, cancellationToken);
        var statsTask = ProbeStatsAsync(address, cancellationToken);
        await Task.WhenAll(webTask, identityTask, statsTask).ConfigureAwait(false);

        (result.WebAdminAvailable, result.WebAdminUrl) = webTask.Result;
        (result.SysDescription, result.SerialNumber, result.SnmpStatus, result.Error) = identityTask.Result;
        result.Stats = statsTask.Result;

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

            try
            {
                using var response = await _http.SendAsync(
                    request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

                // Any answer (incl. 401/403/405) means an admin page is listening.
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
        Task.Run(() => IdentityRead(address, cancellationToken), cancellationToken);

    private static (string? descr, string? serial, string? status, string? error) IdentityRead(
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

    private static Task<PrinterStats?> ProbeStatsAsync(string address, CancellationToken cancellationToken) =>
        Task.Run(() => StatsRead(address, cancellationToken), cancellationToken);

    private static PrinterStats? StatsRead(string address, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var stats = new PrinterStats { ReadUtc = DateTime.UtcNow };

            if (!System.Net.IPAddress.TryParse(address, out var ip))
            {
                return null;
            }

            var endpoint = new System.Net.IPEndPoint(ip, 161);
            var community = new OctetString("public");

            // sysUpTime (hundredths of a second).
            try
            {
                var uptime = Messenger.Get(
                    VersionCode.V2, endpoint, community,
                    new List<Variable> { new(new ObjectIdentifier(SysUpTimeOid)) },
                    SnmpTimeoutMs);

                if (uptime.Count > 0 && long.TryParse(uptime[0].Data?.ToString(), out var ticks))
                {
                    stats.UptimeSeconds = ticks / 100;
                }
            }
            catch (Exception exception)
            {
                Log.Debug(exception, "sysUpTime could not be read.");
            }

            var deviceStatus = WalkColumn(endpoint, community, HrDeviceStatusOid);
            var printerStatus = WalkColumn(endpoint, community, HrPrinterStatusOid);

            var deviceValue = NumericValue(deviceStatus.Values.FirstOrDefault());
            if (deviceValue >= 0 && deviceValue <= int.MaxValue)
            {
                stats.DeviceStatus = (int)deviceValue;
            }

            var printerValue = NumericValue(printerStatus.Values.FirstOrDefault());
            if (printerValue >= 0 && printerValue <= int.MaxValue)
            {
                stats.PrinterStatus = (int)printerValue;
            }

            var errors = WalkColumn(endpoint, community, HrPrinterErrorStateOid);
            foreach (var data in errors.Values)
            {
                var bytes = RawBytes(data);
                if (bytes is not null)
                {
                    stats.DetectedErrors = PrinterStats.DecodeErrorFlags(bytes);
                    break;
                }
            }

            var macs = WalkColumn(endpoint, community, IfPhysAddressOid);
            foreach (var data in macs.Values)
            {
                var bytes = RawBytes(data);
                if (bytes is { Length: > 0 } && bytes.Any(b => b != 0))
                {
                    stats.MacAddress = string.Join(":", bytes.Select(b => b.ToString("X2")));
                    break;
                }
            }

            var pageCounts = WalkColumn(endpoint, community, MarkerPageCountOid);
            long bestPages = 0;
            foreach (var data in pageCounts.Values)
            {
                var pages = NumericValue(data);
                if (pages > bestPages)
                {
                    bestPages = pages;
                }
            }

            if (bestPages > 0)
            {
                stats.TotalPages = bestPages;
            }

            // Ink supplies.
            var descriptions = WalkColumn(endpoint, community, SuppliesDescriptionOid);
            var maxes = WalkColumn(endpoint, community, SuppliesMaxCapacityOid);
            var levels = WalkColumn(endpoint, community, SuppliesLevelOid);

            foreach (var (key, data) in descriptions)
            {
                var name = data?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = "Supply " + key;
                }

                var max = TryGetInt(maxes, key);
                var level = TryGetInt(levels, key);

                stats.Supplies.Add(new MarkerSupply
                {
                    Name = name,
                    Level = level,
                    Max = max,
                    Percent = MarkerSupply.ComputePercent(level, max)
                });
            }

            stats.Supplies = stats.Supplies
                .OrderBy(supply => supply.Name.Contains("black", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(supply => supply.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return stats;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            Log.Debug(exception, "SNMP stats read failed for {Address}.", address);
            return null;
        }
    }

    private static long NumericValue(ISnmpData? data) => data switch
    {
        Integer32 i => i.ToInt32(),
        Counter32 c => c.ToUInt32(),
        Gauge32 g => g.ToUInt32(),
        _ when long.TryParse(data?.ToString(), out var value) => value,
        _ => -1
    };

    private static int TryGetInt(IReadOnlyDictionary<string, ISnmpData?> column, string key)
    {
        if (!column.TryGetValue(key, out var data))
        {
            return -2;
        }

        var value = NumericValue(data);
        return value is < int.MinValue or > int.MaxValue ? -2 : (int)value;
    }

    private static byte[]? RawBytes(ISnmpData? data)
    {
        if (data is not OctetString octets)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream();
            octets.AppendBytesTo(stream);
            return stream.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyDictionary<string, ISnmpData?> WalkColumn(
        System.Net.IPEndPoint endpoint,
        OctetString community,
        string columnOid)
    {
        var result = new Dictionary<string, ISnmpData?>(StringComparer.Ordinal);

        try
        {
            var varBinds = new List<Variable>();
            Messenger.Walk(
                VersionCode.V2,
                endpoint,
                community,
                new ObjectIdentifier(columnOid),
                varBinds,
                SnmpTimeoutMs,
                WalkMode.WithinSubtree);

            foreach (var varBind in varBinds)
            {
                var key = RelativeKey(columnOid, varBind.Id.ToString());
                result[key] = varBind.Data;
            }
        }
        catch (Exception exception)
        {
            Log.Debug(exception, "SNMP walk of {Oid} failed.", columnOid);
        }

        return result;
    }

    private static string RelativeKey(string columnOid, string fullOid) =>
        fullOid.Length > columnOid.Length + 1
            ? fullOid[(columnOid.Length + 1)..]
            : string.Empty;
}
