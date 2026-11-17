using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EpsonResetter.App.Services;
using EpsonResetter.Core.Models;

namespace EpsonResetter.App.ViewModels;

public sealed partial class PrintersViewModel : ViewModelBase, INavigationPage
{
    private readonly Action<PrinterDevice> _showPrinter;
    private readonly AppState _state;
    private System.Collections.Concurrent.ConcurrentDictionary<string, PrinterProbeResult> _probeById = new(StringComparer.OrdinalIgnoreCase);

    public PrintersViewModel(AppServices services, AppState state, Action<PrinterDevice> showPrinter)
    {
        _services = services;
        _state = state;
        _showPrinter = showPrinter;

        OnlyEpson = state.Settings.ShowOnlyEpsonByDefault;

        state.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppState.Printers))
            {
                ApplyFilter();
            }
        };
    }

    private readonly AppServices _services;

    public string Title => "Printers";

    public ObservableCollection<PrinterDevice> FilteredPrinters { get; } = new();

    public Array ConnectionOptions { get; } = new[] { "All", "USB", "Network", "Local", "Unknown" };

    [ObservableProperty]
    private PrinterDevice? _selectedPrinter;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _connectionFilter = "All";

    [ObservableProperty]
    private bool _onlyEpson;

    [ObservableProperty]
    private string _resultSummary = string.Empty;

    [ObservableProperty]
    private string _emptyMessage = string.Empty;

    [ObservableProperty]
    private bool _hasPrinters;

    [ObservableProperty]
    private bool _hasMatches;

    partial void OnSelectedPrinterChanged(PrinterDevice? value)
    {
        if (value is not null)
        {
            _state.SelectedPrinter = value;
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnConnectionFilterChanged(string value) => ApplyFilter();

    partial void OnOnlyEpsonChanged(bool value) => ApplyFilter();

    public Task ActivateAsync(object? parameter = null, CancellationToken cancellationToken = default)
    {
        return LoadProbeResultsAsync();
    }

    private async Task LoadProbeResultsAsync()
    {
        try
        {
            var stored = await _services.ProbeStore.ListAsync().ConfigureAwait(true);
            _probeById = new System.Collections.Concurrent.ConcurrentDictionary<string, PrinterProbeResult>(
                stored
                    .Where(result => !string.IsNullOrWhiteSpace(result.PrinterId))
                    .ToDictionary(result => result.PrinterId, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception exception)
        {
            Serilog.Log.Warning(exception, "Stored probe results could not be loaded.");
        }

        ApplyFilter();
    }

    private void ApplyProbe(PrinterDevice printer)
    {
        if (!_probeById.TryGetValue(printer.Id, out var probe))
        {
            printer.ProbeWebAdmin = null;
            printer.ProbeSerial = null;
            return;
        }

        printer.ProbeWebAdmin = probe.WebAdminAvailable switch
        {
            true => "Detected",
            false => "Not detected",
            _ => "Not probed"
        };

        printer.ProbeSerial = string.IsNullOrWhiteSpace(probe.SerialNumber)
            ? "—"
            : probe.SerialNumber.Trim();
    }

    private void RefreshProbeProps()
    {
        foreach (var printer in _state.Printers)
        {
            ApplyProbe(printer);
        }
    }

    private void ApplyFilter()
    {
        var selectedId = SelectedPrinter?.Id;
        IEnumerable<PrinterDevice> query = _state.Printers;

        if (OnlyEpson)
        {
            query = query.Where(printer => printer.IsEpson);
        }

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var term = SearchText.Trim();
            query = query.Where(printer =>
                printer.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                printer.ModelName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                printer.DriverName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                printer.IpAddress?.Contains(term, StringComparison.OrdinalIgnoreCase) == true);
        }

        if (ConnectionFilter != "All")
        {
            query = query.Where(printer =>
                string.Equals(printer.ConnectionType.ToString(), ConnectionFilter, StringComparison.OrdinalIgnoreCase));
        }

        var filtered = query.ToList();

        RefreshProbeProps();

        FilteredPrinters.Clear();
        foreach (var printer in filtered)
        {
            FilteredPrinters.Add(printer);
        }

        HasPrinters = _state.Printers.Count > 0;
        HasMatches = FilteredPrinters.Count > 0;

        ResultSummary = $"{FilteredPrinters.Count} of {_state.Printers.Count} printer(s) shown";
        EmptyMessage = HasPrinters
            ? "No printer matches the current search and filters."
            : "No printers were found in the Windows print subsystem. Connect a printer and use Rescan.";

        if (selectedId is not null && SelectedPrinter?.Id != selectedId)
        {
            SelectedPrinter = FilteredPrinters.FirstOrDefault(printer => printer.Id == selectedId);
        }
    }

    [RelayCommand]
    private async Task ExportReport()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"epson-resetter-report-{DateTime.Now:yyyyMMdd-HHmmss}.json",
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
            DefaultExt = ".json"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var stored = await _services.ProbeStore.ListAsync().ConfigureAwait(true);
            var probeById = stored.ToDictionary(item => item.PrinterId, StringComparer.OrdinalIgnoreCase);

            var report = new
            {
                generatedAtUtc = DateTime.UtcNow,
                machine = Environment.MachineName,
                printerCount = _state.Printers.Count,
                printers = _state.Printers.Select(printer => new
                {
                    printer.Id,
                    printer.Name,
                    printer.ModelName,
                    printer.DriverName,
                    ConnectionType = printer.ConnectionType.ToString(),
                    printer.PortName,
                    Condition = printer.Condition.ToString(),
                    printer.IpAddress,
                    printer.Manufacturer,
                    printer.IsEpson,
                    printer.IsDefault,
                    Probe = probeById.TryGetValue(printer.Id, out var probe)
                        ? new
                        {
                            probe.WebAdminAvailable,
                            probe.WebAdminUrl,
                            probe.SerialNumber,
                            probe.SnmpStatus,
                            probe.Address,
                            Stats = probe.Stats is null
                                ? null
                                : new
                                {
                                    probe.Stats.DeviceStatus,
                                    probe.Stats.PrinterStatus,
                                    probe.Stats.DetectedErrors,
                                    probe.Stats.UptimeSeconds,
                                    probe.Stats.MacAddress,
                                    probe.Stats.TotalPages,
                                    Supplies = probe.Stats.Supplies.Select(supply => new
                                    {
                                        supply.Name,
                                        supply.Level,
                                        supply.Max,
                                        supply.Percent
                                    })
                                }
                        }
                        : null
                })
            };

            var json = System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true
            });

            await System.IO.File.WriteAllTextAsync(dialog.FileName, json).ConfigureAwait(true);
            _state.StatusMessage = $"Report exported to {System.IO.Path.GetFileName(dialog.FileName)}";

            try
            {
                await _services.Activity.AddAsync(new ActivityRecord
                {
                    PrinterName = "(all printers)",
                    Action = "Report.Export",
                    Result = ActivityResult.Success,
                    Details = dialog.FileName
                }).ConfigureAwait(true);
            }
            catch (Exception exception)
            {
                Serilog.Log.Warning(exception, "Export activity could not be recorded.");
            }
        }
        catch (Exception exception)
        {
            Serilog.Log.Error(exception, "Report export failed.");
            SetError("Report export failed: " + exception.Message);
        }
    }

    [RelayCommand]
    private async Task DetectAll()
    {
        var printers = _state.Printers.ToList();
        if (printers.Count == 0)
        {
            _state.StatusMessage = "No printers to scan. Use Rescan first.";
            return;
        }

        IsBusy = true;

        try
        {
            var done = 0;
            var webAdminFound = 0;
            var serialFound = 0;
            using var gate = new SemaphoreSlim(3);

            var tasks = printers.Select(async printer =>
            {
                await gate.WaitAsync().ConfigureAwait(false);

                PrinterProbeResult probe;
                try
                {
                    probe = await _services.Probes.ProbeAsync(printer).ConfigureAwait(false);
                    try
                    {
                        await _services.ProbeStore.UpsertAsync(probe).ConfigureAwait(false);
                    }
                    catch (Exception exception)
                    {
                        Serilog.Log.Warning(exception, "Probe result for {Printer} could not be saved.", printer.Name);
                    }
                }
                catch (Exception exception)
                {
                    probe = new PrinterProbeResult
                    {
                        PrinterId = printer.Id,
                        PrinterName = printer.Name,
                        Address = printer.IpAddress,
                        Error = exception.Message,
                        UpdatedUtc = DateTime.UtcNow
                    };
                }
                finally
                {
                    gate.Release();
                }

                Interlocked.Increment(ref done);
                if (probe.WebAdminAvailable == true)
                {
                    Interlocked.Increment(ref webAdminFound);
                }

                if (!string.IsNullOrWhiteSpace(probe.SerialNumber))
                {
                    Interlocked.Increment(ref serialFound);
                }

                _probeById[printer.Id] = probe;

                _state.StatusMessage = $"Full scan: {done} of {printers.Count} ({printer.Name})...";
            }).ToList();

            await Task.WhenAll(tasks).ConfigureAwait(true);

            ApplyFilter();

            var summary = $"Full scan complete: {printers.Count} printer(s) — {webAdminFound} Web Admin page(s) found, {serialFound} serial number(s) read.";
            _state.StatusMessage = summary;

            try
            {
                await _services.Activity.AddAsync(new ActivityRecord
                {
                    PrinterName = "(all printers)",
                    Action = "Probe.DetectAll",
                    Result = ActivityResult.Success,
                    Details = summary
                }).ConfigureAwait(true);
            }
            catch (Exception exception)
            {
                Serilog.Log.Warning(exception, "Full scan activity could not be recorded.");
            }
        }
        catch (Exception exception)
        {
            Serilog.Log.Error(exception, "Full scan failed.");
            SetError("Full scan failed: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task Refresh()
    {
        await _state.ScanAsync().ConfigureAwait(true);
        ApplyFilter();
    }

    [RelayCommand]
    private void OpenDetails(PrinterDevice? printer)
    {
        if (printer is not null)
        {
            _showPrinter(printer);
        }
    }

    [RelayCommand]
    private void ClearFilters()
    {
        SearchText = string.Empty;
        ConnectionFilter = "All";
        OnlyEpson = false;
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
    }
}