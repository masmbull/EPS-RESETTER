using EpsonResetter.App.Services;
using EpsonResetter.App.ViewModels;
using EpsonResetter.Core.Models;
using EpsonResetter.Core.Services;
using EpsonResetter.Core.Settings;

namespace EpsonResetter.Tests;

public sealed class FakePrinterProbe : IPrinterProbe
{
    public bool WebAdminAvailable { get; set; } = true;
    public string Url { get; set; } = "https://192.168.1.50/";
    public string Serial { get; set; } = "SN1234567890";
    public string Description { get; set; } = "EPSON ET-2850 Series";
    public int CallCount { get; private set; }

    public Task<PrinterProbeResult> ProbeAsync(PrinterDevice printer, CancellationToken cancellationToken = default)
    {
        CallCount++;
        return Task.FromResult(new PrinterProbeResult
        {
            PrinterId = printer.Id,
            PrinterName = printer.Name,
            Address = printer.IpAddress,
            WebAdminAvailable = WebAdminAvailable,
            WebAdminUrl = WebAdminAvailable ? Url : null,
            SerialNumber = Serial,
            SysDescription = Description,
            SnmpStatus = "ok",
            UpdatedUtc = DateTime.UtcNow
        });
    }
}

[Collection("SqlitePath")]
public sealed class ProbeTests : IDisposable
{
    private readonly string _directory;

    public ProbeTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "epson-resetter-tests", Guid.NewGuid().ToString("N"));
        EpsonResetter.Infrastructure.Persistence.SqliteDatabase.CurrentDatabasePath = Path.Combine(_directory, "test.db");
    }

    public void Dispose()
    {
        EpsonResetter.Infrastructure.Persistence.SqliteDatabase.ResetToDefaultPath();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        if (Directory.Exists(_directory))
        {
            try
            {
                Directory.Delete(_directory, recursive: true);
            }
            catch (IOException)
            {
                // Best effort cleanup.
            }
        }
    }

    [Fact]
    public async Task Probe_Store_Roundtrip_Upserts_And_Reads_Back()
    {
        var services = new AppServices(new AppSettings());

        await services.ProbeStore.UpsertAsync(new PrinterProbeResult
        {
            PrinterId = "printer-1",
            PrinterName = "EPSON ET-2850",
            Address = "192.168.1.50",
            WebAdminAvailable = true,
            WebAdminUrl = "https://192.168.1.50/",
            SerialNumber = "SN111",
            SnmpStatus = "ok",
            UpdatedUtc = new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc)
        });

        await services.ProbeStore.UpsertAsync(new PrinterProbeResult
        {
            PrinterId = "printer-1",
            PrinterName = "EPSON ET-2850",
            Address = "192.168.1.50",
            WebAdminAvailable = false,
            WebAdminUrl = null,
            SerialNumber = "SN222",
            SnmpStatus = "ok",
            UpdatedUtc = DateTime.UtcNow
        });

        var stored = await services.ProbeStore.ListAsync();

        var single = Assert.Single(stored);
        Assert.Equal("SN222", single.SerialNumber);
        Assert.False(single.WebAdminAvailable);
    }

    [Fact]
    public async Task Full_Scan_Detects_Web_Admin_And_Serial_For_All_Printers()
    {
        var fakeProbe = new FakePrinterProbe();
        var services = new AppServices(new AppSettings()) { Probes = fakeProbe };
        var state = new AppState(services);
        var vm = new PrintersViewModel(services, state, _ => { });

        state.Printers = new System.Collections.ObjectModel.ObservableCollection<PrinterDevice>
        {
            new PrinterDevice
            {
                Id = "et2850",
                Name = "EPSON ET-2850",
                ModelName = "ET-2850",
                DriverName = "EPSON ET-2850",
                ConnectionType = PrinterConnectionType.Network,
                PortName = "192.168.1.50",
                IpAddress = "192.168.1.50",
                Manufacturer = "Epson",
                DetectedAtUtc = DateTime.UtcNow
            },
            new PrinterDevice
            {
                Id = "l5290",
                Name = "EPSON L5290",
                ModelName = "L5290",
                DriverName = "EPSON L5290 Series",
                ConnectionType = PrinterConnectionType.Network,
                PortName = "192.168.1.51",
                IpAddress = "192.168.1.51",
                Manufacturer = "Epson",
                DetectedAtUtc = DateTime.UtcNow
            }
        };

        await vm.ActivateAsync();
        await vm.DetectAllCommand.ExecuteAsync(null);

        Assert.Equal(2, fakeProbe.CallCount);
        Assert.All(vm.FilteredPrinters, p => Assert.Equal("Detected", p.ProbeWebAdmin));
        Assert.All(vm.FilteredPrinters, p => Assert.Equal("SN1234567890", p.ProbeSerial));

        var stored = await services.ProbeStore.ListAsync();
        Assert.Equal(2, stored.Count);
        Assert.Contains(stored, r => r.SerialNumber == "SN1234567890");
    }

    [Fact]
    public async Task Full_Scan_Survives_Probe_Failure()
    {
        var services = new AppServices(new AppSettings())
        {
            Probes = new ThrowingProbe()
        };
        var state = new AppState(services);
        var vm = new PrintersViewModel(services, state, _ => { });

        state.Printers = new System.Collections.ObjectModel.ObservableCollection<PrinterDevice>
        {
            TestPrinters.NetworkPrinter("EPSON ET-2850", "192.168.1.50")
        };

        await vm.ActivateAsync();
        await vm.DetectAllCommand.ExecuteAsync(null);

        Assert.Contains("Full scan complete", state.StatusMessage);
    }

    private sealed class ThrowingProbe : IPrinterProbe
    {
        public Task<PrinterProbeResult> ProbeAsync(PrinterDevice printer, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Simulated probe failure");
    }
}
