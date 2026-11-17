using System.Globalization;
using System.Text.RegularExpressions;
using EpsonResetter.Core.Models;
using EpsonResetter.Core.Services;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Serilog;

namespace EpsonResetter.Infrastructure.Epson;

/// <summary>
/// Implements the documented EPSON-CTRL-over-SNMP protocol
/// (the same command framing used by the public open-source tools):
///   - read  EEPROM bytes with opcode 0x41 ('A')
///   - write EEPROM bytes with opcode 0x42 ('B')
/// The printer answers with 'EE:xxxxxx' payloads for reads, and ':OK;' / ':NA;' for writes.
/// </summary>
public sealed class EpsonWasteInkResetter : IEpsonWasteInkResetter
{
    private const string EpsonCtrlToOid = "1.3.6.1.4.1.1248.1.2.2.44.1.1.2.1";
    private const string SysDescrOid = "1.3.6.1.2.1.1.1.0";
    private const int SnmpTimeoutMs = 2500;

    public EpsonResetDetection Detect(PrinterDevice printer)
    {
        ArgumentNullException.ThrowIfNull(printer);

        var sysDescr = string.Join(' ', new[] { printer.Manufacturer, printer.ModelName, printer.DriverName }).Trim();
        var profile = EpsonResetProfile.Detect(sysDescr);

        return new EpsonResetDetection
        {
            PrinterName = printer.Name,
            SysDescription = sysDescr,
            Supported = profile is not null,
            ProfileName = profile?.Name ?? string.Empty,
            UnsupportedReason = profile is null
                ? "This printer model is not in the supported Epson reset database."
                : null
        };
    }

    public Task<EpsonWasteInkStatus> ReadStatusAsync(PrinterDevice printer, CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            var address = NetworkAddress(printer);
            if (address is null)
            {
                return new EpsonWasteInkStatus
                {
                    ModelName = printer.ModelName,
                    Supported = false,
                    Error = "No IP address found — reset needs a network address."
                };
            }

            var sysDescr = SnmpGet(address, SysDescrOid);
            var profile = EpsonResetProfile.Detect(sysDescr);

            if (profile is null)
            {
                return new EpsonWasteInkStatus
                {
                    ModelName = sysDescr ?? printer.ModelName,
                    Supported = false,
                    Error = "Model not supported by the reset function."
                };
            }

            var mainBytes = ReadBytes(address, profile.WasteCounterOids, profile);
            var borderlessBytes = profile.BorderlessCounterOids.Length == 0 ? null : ReadBytes(address, profile.BorderlessCounterOids, profile);

            if (mainBytes is null)
            {
                return new EpsonWasteInkStatus
                {
                    ModelName = sysDescr ?? printer.ModelName,
                    Supported = true,
                    Error = "Could not read the waste ink counter — the printer refused the request."
                };
            }

            return new EpsonWasteInkStatus
            {
                ModelName = sysDescr ?? printer.ModelName,
                Supported = true,
                MainWastePercent = ToPercent(mainBytes, 62.07),
                BorderlessWastePercent = borderlessBytes is null ? null : ToPercent(borderlessBytes, 62.07),
                RawCounterHex = Convert.ToHexString(mainBytes),
                SerialNumber = ExtractSerial(sysDescr)
            };
        }, cancellationToken);

    public Task<EpsonResetReport> ResetAsync(PrinterDevice printer, bool dryRun, CancellationToken cancellationToken = default) =>
        Task.Run(() => Reset(printer, dryRun, cancellationToken), cancellationToken);

    private EpsonResetReport Reset(PrinterDevice printer, bool dryRun, CancellationToken cancellationToken)
    {
        var log = new List<string>();
        var address = NetworkAddress(printer);

        if (address is null)
        {
            return new EpsonResetReport { Success = false, Error = "No IP address — reset needs a network address.", Log = log };
        }

        var sysDescr = SnmpGet(address, SysDescrOid);
        var profile = EpsonResetProfile.Detect(sysDescr);

        if (profile is null)
        {
            return new EpsonResetReport { Success = false, Error = $"Model not supported: {sysDescr ?? printer.ModelName}", Log = log };
        }

        log.Add($"Model: {sysDescr}");
        log.Add($"Profile: {profile.Name}");

        if (!dryRun)
        {
            log.Add("READ pre-write counters...");
            var preMain = ReadBytes(address, profile.WasteCounterOids, profile);
            if (preMain is null)
            {
                return new EpsonResetReport
                {
                    Success = false,
                    Error = "Could not read the waste ink counter; aborting before touching the printer.",
                    Log = log
                };
            }

            log.Add($"PRE  {Hex(preMain)}");
        }

        var written = 0;
        var changed = 0;

        foreach (var (oid, value) in profile.ResetBytes.OrderBy(pair => pair.Key))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var previous = dryRun ? null : ReadByte(address, (byte)oid, profile);
            log.Add(dryRun
                ? $"DRYRUN write {oid} = {value:X2}"
                : $"WRITE {oid} = {value:X2} (was {(previous is null ? "?" : previous.Value.ToString("X2", CultureInfo.InvariantCulture))})");

            if (!dryRun)
            {
                var ok = WriteByte(address, (byte)oid, (byte)value, profile);
                if (!ok)
                {
                    log.Add($"FAIL {oid} — write refused by printer.");
                    return new EpsonResetReport
                    {
                        Success = false,
                        Error = $"Write to EEPROM address {oid} was refused.",
                        BytesWritten = written,
                        BytesChanged = changed,
                        Log = log
                    };
                }

                written++;
                if (previous != value)
                {
                    changed++;
                }

                Thread.Sleep(profile.InterRequestDelayMs);
            }
        }

        if (profile.CommitMask.Count > 0)
        {
            if (dryRun)
            {
                log.Add($"DRYRUN commit mask {string.Join(",", profile.CommitMask.Select(p => $"{p.Key}&=0x{p.Value:X2}"))}");
            }
            else
            {
                log.Add("COMMIT applying completion mask...");
                foreach (var (oid, mask) in profile.CommitMask)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var current = ReadByte(address, (byte)oid, profile);
                    if (current is null)
                    {
                        log.Add($"FAIL commit {oid} — unreadable; aborting.");
                        return new EpsonResetReport
                        {
                            Success = false,
                            Error = $"Could not read completion flag at {oid}; aborting.",
                            BytesWritten = written,
                            BytesChanged = changed,
                            Log = log
                        };
                    }

                    var masked = (byte)(current.Value & mask);
                    if (masked == current.Value)
                    {
                        log.Add($"COMMIT {oid} already {current.Value:X2} — nothing to change.");
                        continue;
                    }

                    if (!WriteByte(address, (byte)oid, masked, profile))
                    {
                        log.Add($"FAIL commit {oid} — refused.");
                        return new EpsonResetReport
                        {
                            Success = false,
                            Error = $"Completion commit at {oid} was refused.",
                            BytesWritten = written,
                            BytesChanged = changed,
                            Log = log
                        };
                    }

                    written++;
                    Thread.Sleep(profile.InterRequestDelayMs);
                }
            }
        }

        if (!dryRun)
        {
            log.Add("VERIFY reading back counters...");
            var postMain = ReadBytes(address, profile.WasteCounterOids, profile);
            var postBorderless = profile.BorderlessCounterOids.Length == 0
                ? null
                : ReadBytes(address, profile.BorderlessCounterOids, profile);

            log.Add($"POST {(postMain is null ? "unreadable" : Hex(postMain))}");

            var allZero = postMain is not null && postMain.All(b => b == 0)
                && (postBorderless is null || postBorderless.All(b => b == 0));

            log.Add(allZero
                ? "VERIFIED: counters read back as zero."
                : "WARNING: counters do not read back as zero — the printer may need a power cycle or a different profile.");
        }

        return new EpsonResetReport
        {
            Success = true,
            BytesWritten = written,
            BytesChanged = changed,
            Log = log,
            DryRun = dryRun
        };
    }

    private static string? NetworkAddress(PrinterDevice printer)
    {
        if (!string.IsNullOrWhiteSpace(printer.IpAddress))
        {
            return printer.IpAddress.Trim();
        }

        var match = Regex.Match(printer.PortName ?? string.Empty, @"(?:\[|\b)([0-9a-fA-F:%.]{2,39})(?:\]|\b)");
        return match.Success ? match.Value : null;
    }

    private string? SnmpGet(string address, string oid)
    {
        try
        {
            var variable = new Variable(new ObjectIdentifier(oid));
            var bindings = new List<Variable> { variable };

            var response = Messenger.Get(VersionCode.V1,
                new System.Net.IPEndPoint(System.Net.IPAddress.Parse(address), 161),
                new OctetString("public"),
                bindings,
                SnmpTimeoutMs);

            return response.Count == 0 ? null : response[0].Data?.ToString();
        }
        catch (Exception exception)
        {
            Log.Debug(exception, "SNMP GET {Oid} failed.", oid);
            return null;
        }
    }

    private byte[]? ReadBytes(string address, IReadOnlyList<int> oids, EpsonResetProfile profile)
    {
        var data = new List<byte>();

        foreach (var oid in oids)
        {
            var variable = new Variable(new ObjectIdentifier(BuildReadOid((ushort)oid, profile)));

            try
            {
                var response = Messenger.Get(VersionCode.V1,
                    new System.Net.IPEndPoint(System.Net.IPAddress.Parse(address), 161),
                    new OctetString("public"),
                    new List<Variable> { variable },
                    SnmpTimeoutMs);

                if (response.Count == 0)
                {
                    return null;
                }

                var text = response[0].Data?.ToString();
                var match = text is null ? Match.Empty : Regex.Match(text, @"EE:([0-9A-Fa-f]{4})([0-9A-Fa-f]{2})");
                if (!match.Success)
                {
                    return null;
                }

                var returnedAddress = Convert.ToUInt16(match.Groups[1].Value, 16);
                var value = Convert.ToByte(match.Groups[2].Value, 16);

                if (returnedAddress != oid)
                {
                    return null;
                }

                data.Add(value);
            }
            catch (Exception exception)
            {
                Log.Debug(exception, "EEPROM read failed at {Oid}", oid);
                return null;
            }
        }

        return data.ToArray();
    }

    private byte? ReadByte(string address, byte oid, EpsonResetProfile profile)
    {
        var result = ReadBytes(address, new List<int> { oid }, profile);
        return result is { Length: 1 } ? result[0] : null;
    }

    private bool WriteByte(string address, byte oid, byte value, EpsonResetProfile profile)
    {
        var variable = new Variable(new ObjectIdentifier(BuildWriteOid((ushort)oid, value, profile)));

        try
        {
            var response = Messenger.Get(VersionCode.V1,
                new System.Net.IPEndPoint(System.Net.IPAddress.Parse(address), 161),
                new OctetString("public"),
                new List<Variable> { variable },
                SnmpTimeoutMs);

            var text = response.Count == 0 ? null : response[0].Data?.ToString();
            return text is not null && text.Contains(":OK;", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception)
        {
            Log.Debug(exception, "EEPROM write failed at {Oid}", oid);
            return false;
        }
    }

    public static string BuildReadOid(ushort address, EpsonResetProfile profile)
        => BuildOid(address, 0x41 /* 'A' */, profile, value: null);

    public static string BuildWriteOid(ushort address, byte value, EpsonResetProfile profile)
        => BuildOid(address, 0x42 /* 'B' */, profile, value: value);

    private static string BuildOid(ushort address, byte opcode, EpsonResetProfile profile, byte? value)
    {
        var msb = (byte)(address >> 8);
        var lsb = (byte)(address & 0xff);

        var payload = new List<byte>
        {
            profile.ReadKeyLow,
            profile.ReadKeyHigh,
            opcode,
            (byte)~opcode,
            (byte)(((opcode >> 1) & 0x7f) | ((opcode << 7) & 0x80)),
            lsb,
            msb
        };

        if (opcode == 0x42)
        {
            payload.Add(value!.Value);
        }

        if (opcode == 0x42)
        {
            payload.AddRange(profile.WriteKey.Select(b => (byte)(b + 1)));
        }

        var cmd = new List<byte> { 124, 124 }; // '||'
        cmd.AddRange(BitConverter.GetBytes((ushort)payload.Count));
        cmd.AddRange(payload);

        return EpsonCtrlToOid + "." + string.Join(".", cmd);
    }

    private static string Hex(byte[] bytes) => Convert.ToHexString(bytes);

    private static double ToPercent(byte[] bytes, double divider)
    {
        var level = 0;
        for (var i = 0; i < bytes.Length; i++)
        {
            level |= bytes[i] << (8 * i);
        }

        return divider <= 0 ? level : Math.Round(level / divider, 2);
    }

    private static string? ExtractSerial(string? sysDescr)
    {
        if (string.IsNullOrWhiteSpace(sysDescr))
        {
            return null;
        }

        var match = Regex.Match(sysDescr, @"\b[A-Z]{1,3}-[A-Z0-9-]{6,}\b|\b[A-Z]{2,3}[0-9]{6,}\b");
        return match.Success ? match.Value : null;
    }
}
