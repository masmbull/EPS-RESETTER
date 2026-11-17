using System.Text.Json;
using EpsonResetter.Core.Models;
using EpsonResetter.Core.Services;
using Microsoft.Data.Sqlite;

namespace EpsonResetter.Infrastructure.Persistence;

public sealed class SqliteProbeStore : IProbeStore
{
    public async Task UpsertAsync(PrinterProbeResult result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);

        await using var connection = SqliteDatabase.OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText = """
            INSERT INTO probe_info (printer_id, printer_name, address, web_admin_reachable, web_admin_url,
                                    serial_number, sys_description, snmp_status, error, updated_at_utc,
                                    mac_address, total_pages, uptime_seconds, device_status, printer_status,
                                    error_flags, supplies_json, stats_capture_utc)
            VALUES ($id, $name, $address, $webAdmin, $url, $serial, $descr, $status, $error, $updated,
                    $mac, $pages, $uptime, $devStatus, $printStatus, $errors, $supplies, $statsCaptured)
            ON CONFLICT(printer_id) DO UPDATE SET
                printer_name = excluded.printer_name,
                address = excluded.address,
                web_admin_reachable = excluded.web_admin_reachable,
                web_admin_url = excluded.web_admin_url,
                serial_number = excluded.serial_number,
                sys_description = excluded.sys_description,
                snmp_status = excluded.snmp_status,
                error = excluded.error,
                updated_at_utc = excluded.updated_at_utc,
                mac_address = excluded.mac_address,
                total_pages = excluded.total_pages,
                uptime_seconds = excluded.uptime_seconds,
                device_status = excluded.device_status,
                printer_status = excluded.printer_status,
                error_flags = excluded.error_flags,
                supplies_json = excluded.supplies_json,
                stats_capture_utc = excluded.stats_capture_utc;
            """;

        command.Parameters.AddWithValue("$id", result.PrinterId);
        command.Parameters.AddWithValue("$name", result.PrinterName);
        command.Parameters.AddWithValue("$address", (object?)result.Address ?? DBNull.Value);
        command.Parameters.AddWithValue("$webAdmin", result.WebAdminAvailable is null ? DBNull.Value : (result.WebAdminAvailable.Value ? 1 : 0));
        command.Parameters.AddWithValue("$url", (object?)result.WebAdminUrl ?? DBNull.Value);
        command.Parameters.AddWithValue("$serial", (object?)result.SerialNumber ?? DBNull.Value);
        command.Parameters.AddWithValue("$descr", (object?)result.SysDescription ?? DBNull.Value);
        command.Parameters.AddWithValue("$status", (object?)result.SnmpStatus ?? DBNull.Value);
        command.Parameters.AddWithValue("$error", (object?)result.Error ?? DBNull.Value);
        command.Parameters.AddWithValue("$updated", SqliteActivityStore.ToStoredTime(result.UpdatedUtc));

        var stats = result.Stats;
        command.Parameters.AddWithValue("$mac", (object?)stats?.MacAddress ?? DBNull.Value);
        command.Parameters.AddWithValue("$pages", stats?.TotalPages is null ? DBNull.Value : stats.TotalPages.Value);
        command.Parameters.AddWithValue("$uptime", stats?.UptimeSeconds is null ? DBNull.Value : stats.UptimeSeconds.Value);
        command.Parameters.AddWithValue("$devStatus", stats?.DeviceStatus is null ? DBNull.Value : stats.DeviceStatus.Value);
        command.Parameters.AddWithValue("$printStatus", stats?.PrinterStatus is null ? DBNull.Value : stats.PrinterStatus.Value);
        command.Parameters.AddWithValue("$errors", (object?)stats?.DetectedErrors ?? DBNull.Value);
        command.Parameters.AddWithValue("$supplies", stats is null ? DBNull.Value : JsonSerializer.Serialize(stats.Supplies));
        command.Parameters.AddWithValue("$statsCaptured", stats is null ? DBNull.Value : SqliteActivityStore.ToStoredTime(stats.ReadUtc));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PrinterProbeResult>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = SqliteDatabase.OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT id, printer_id, printer_name, address, web_admin_reachable, web_admin_url,
                   serial_number, sys_description, snmp_status, error, updated_at_utc,
                   mac_address, total_pages, uptime_seconds, device_status, printer_status,
                   error_flags, supplies_json, stats_capture_utc
            FROM probe_info
            ORDER BY printer_name COLLATE NOCASE;
            """;

        var results = new List<PrinterProbeResult>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var result = new PrinterProbeResult
            {
                Id = reader.GetInt64(0),
                PrinterId = reader.GetString(1),
                PrinterName = reader.GetString(2),
                Address = reader.IsDBNull(3) ? null : reader.GetString(3),
                WebAdminAvailable = reader.IsDBNull(4) ? null : reader.GetInt32(4) == 1,
                WebAdminUrl = reader.IsDBNull(5) ? null : reader.GetString(5),
                SerialNumber = reader.IsDBNull(6) ? null : reader.GetString(6),
                SysDescription = reader.IsDBNull(7) ? null : reader.GetString(7),
                SnmpStatus = reader.IsDBNull(8) ? null : reader.GetString(8),
                Error = reader.IsDBNull(9) ? null : reader.GetString(9),
                UpdatedUtc = SqliteActivityStore.FromStoredTime(reader.GetString(10))
            };

            var stats = new PrinterStats
            {
                MacAddress = reader.IsDBNull(11) ? null : reader.GetString(11),
                TotalPages = reader.IsDBNull(12) ? null : reader.GetInt64(12),
                UptimeSeconds = reader.IsDBNull(13) ? null : reader.GetInt64(13),
                DeviceStatus = reader.IsDBNull(14) ? null : reader.GetInt32(14),
                PrinterStatus = reader.IsDBNull(15) ? null : reader.GetInt32(15),
                DetectedErrors = reader.IsDBNull(16) ? null : reader.GetString(16),
                ReadUtc = reader.IsDBNull(18) ? DateTime.UtcNow : SqliteActivityStore.FromStoredTime(reader.GetString(18))
            };

            if (!reader.IsDBNull(17))
            {
                try
                {
                    stats.Supplies = JsonSerializer.Deserialize<List<MarkerSupply>>(reader.GetString(17)) ?? new();
                }
                catch (JsonException)
                {
                    stats.Supplies = new();
                }
            }

            result.Stats = stats;
            results.Add(result);
        }

        return results;
    }
}
