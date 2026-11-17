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
                                    serial_number, sys_description, snmp_status, error, updated_at_utc)
            VALUES ($id, $name, $address, $webAdmin, $url, $serial, $descr, $status, $error, $updated)
            ON CONFLICT(printer_id) DO UPDATE SET
                printer_name = excluded.printer_name,
                address = excluded.address,
                web_admin_reachable = excluded.web_admin_reachable,
                web_admin_url = excluded.web_admin_url,
                serial_number = excluded.serial_number,
                sys_description = excluded.sys_description,
                snmp_status = excluded.snmp_status,
                error = excluded.error,
                updated_at_utc = excluded.updated_at_utc;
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

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PrinterProbeResult>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = SqliteDatabase.OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT id, printer_id, printer_name, address, web_admin_reachable, web_admin_url,
                   serial_number, sys_description, snmp_status, error, updated_at_utc
            FROM probe_info
            ORDER BY printer_name COLLATE NOCASE;
            """;

        var results = new List<PrinterProbeResult>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            results.Add(new PrinterProbeResult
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
            });
        }

        return results;
    }
}
