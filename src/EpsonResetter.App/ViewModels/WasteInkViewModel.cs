using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EpsonResetter.App.Services;
using EpsonResetter.Core.Compatibility;
using EpsonResetter.Core.Models;
using EpsonResetter.Core.WasteInk;
using EpsonResetter.Core.WebAdmin;
using Serilog;

namespace EpsonResetter.App.ViewModels;

public sealed partial class WasteInkViewModel : ViewModelBase, INavigationPage
{
    private readonly AppServices _services;
    private readonly AppState _state;

    public WasteInkViewModel(AppServices services, AppState state)
    {
        _services = services;
        _state = state;
    }

    public string Title => "Waste Ink Counter";

    [ObservableProperty]
    private PrinterDevice? _printer;

    [ObservableProperty]
    private bool _hasPrinter;

    [ObservableProperty]
    private string _modelText = string.Empty;

    [ObservableProperty]
    private bool _isKnownModel;

    public string KnownModelText => IsKnownModel ? "Yes" : "No";

    partial void OnIsKnownModelChanged(bool value) => OnPropertyChanged(nameof(KnownModelText));

    [ObservableProperty]
    private string _supportLevel = "Unknown";

    [ObservableProperty]
    private string _supportMessage = "Select a printer to check model compatibility.";

    [ObservableProperty]
    private string _counterText = "Not read";

    [ObservableProperty]
    private string _counterMessage = "Read the counter only through a verified, permitted method.";

    [ObservableProperty]
    private bool _padInspected;

    [ObservableProperty]
    private bool _ownerAuthorised;

    [ObservableProperty]
    private bool _methodConfirmed;

    [ObservableProperty]
    private bool _hasEvaluated;

    [ObservableProperty]
    private bool _isEligible;

    [ObservableProperty]
    private string _eligibilityCode = string.Empty;

    [ObservableProperty]
    private string _eligibilitySummary = "Not evaluated yet.";

    [ObservableProperty]
    private ObservableCollection<string> _eligibilityReasons = new();

    [ObservableProperty]
    private ModelProfile? _profile;

    [ObservableProperty]
    private string _resetProfileName = "Not detected yet. Click 'Detect model'.";

    [ObservableProperty]
    private bool _isResetSupported;

    [ObservableProperty]
    private string _resetDetectionDetail = string.Empty;

    [ObservableProperty]
    private string _serialNumber = string.Empty;

    [ObservableProperty]
    private double? _mainWastePercent;

    [ObservableProperty]
    private double? _borderlessWastePercent;

    [ObservableProperty]
    private bool _dryRun = true;

    [ObservableProperty]
    private bool _isResetting;

    [ObservableProperty]
    private string _resetSummary = string.Empty;

    [ObservableProperty]
    private ObservableCollection<string> _resetLog = new();

    [ObservableProperty]
    private ObservableCollection<EpsonUsbPrinterItem> _usbPrinters = new();

    [ObservableProperty]
    private string _usbStatus = string.Empty;

    public bool CanReset => IsResetSupported
        && PadInspected
        && OwnerAuthorised
        && MethodConfirmed
        && !IsResetting;

    partial void OnPrinterChanged(PrinterDevice? value)
    {
        HasPrinter = value is not null;
        LoadProfile();
        _ = RefreshDetectionAsync();
    }

    private async Task RefreshDetectionAsync()
    {
        if (Printer is null)
        {
            ResetProfileName = "Select a printer first.";
            IsResetSupported = false;
            ResetDetectionDetail = string.Empty;
            SerialNumber = string.Empty;
            MainWastePercent = null;
            BorderlessWastePercent = null;
            NotifyCanReset();
            return;
        }

        var detection = _services.WasteInkResetter.Detect(Printer);
        ResetProfileName = detection.Supported
            ? $"Supported — {detection.ProfileName}"
            : "Not supported";
        IsResetSupported = detection.Supported;
        ResetDetectionDetail = detection.Supported
            ? detection.SysDescription
            : detection.UnsupportedReason ?? "Model not in the supported list.";
        NotifyCanReset();

        try
        {
            var status = await _services.WasteInkResetter.ReadStatusAsync(Printer).ConfigureAwait(true);
            if (status.Error is not null)
            {
                ResetDetectionDetail = $"{ResetDetectionDetail} · Read: {status.Error}";
                SerialNumber = string.Empty;
                MainWastePercent = null;
                BorderlessWastePercent = null;
                return;
            }

            SerialNumber = status.SerialNumber ?? string.Empty;
            MainWastePercent = status.MainWastePercent;
            BorderlessWastePercent = status.BorderlessWastePercent;
            if (!string.IsNullOrWhiteSpace(status.RawCounterHex))
            {
                ResetDetectionDetail = $"{ResetDetectionDetail} · Raw: {status.RawCounterHex}";
            }
        }
        catch (Exception exception)
        {
            Log.Debug(exception, "Waste ink counter read failed during detection.");
            SerialNumber = string.Empty;
            MainWastePercent = null;
            BorderlessWastePercent = null;
        }
    }

    partial void OnIsResetSupportedChanged(bool value) => NotifyCanReset();

    partial void OnPadInspectedChanged(bool value) => NotifyCanReset();

    partial void OnOwnerAuthorisedChanged(bool value) => NotifyCanReset();

    partial void OnMethodConfirmedChanged(bool value) => NotifyCanReset();

    partial void OnIsResettingChanged(bool value) => NotifyCanReset();

    private void NotifyCanReset()
    {
        OnPropertyChanged(nameof(CanReset));
        ResetWasteInkCommand.NotifyCanExecuteChanged();
    }

    public Task ActivateAsync(object? parameter = null, CancellationToken cancellationToken = default)
    {
        var printer = parameter as PrinterDevice ?? _state.SelectedPrinter;

        if (Printer?.Id != printer?.Id)
        {
            Printer = printer;
        }

        return RefreshDetectionAsync();
    }

    private void LoadProfile()
    {
        if (Printer is null)
        {
            ModelText = string.Empty;
            IsKnownModel = false;
            SupportLevel = "Unknown";
            SupportMessage = "Select a printer to check model compatibility.";
            CounterText = "Not read";
            CounterMessage = "Read the counter only through a verified, permitted method.";
            HasEvaluated = false;
            EligibilityReasons = new ObservableCollection<string>();
            EligibilitySummary = "Not evaluated yet.";
            Profile = null;
            return;
        }

        var profile = _services.Registry.Find(Printer.ModelName);
        Profile = profile;
        ModelText = Printer.ModelName;
        IsKnownModel = profile is not null;
        SupportLevel = profile is null
            ? "Unknown"
            : profile.SupportsReset
                ? "Supported"
                : "Unsupported";
        SupportMessage = profile?.SupportSummary
                         ?? $"The model '{Printer.ModelName}' is not in the compatibility registry.";

        PadInspected = false;
        OwnerAuthorised = false;
        MethodConfirmed = false;
        HasEvaluated = false;
        EligibilityReasons = new ObservableCollection<string>();
        EligibilitySummary = "Not evaluated yet.";
        CounterText = "Not read";
        CounterMessage = "Read the counter only through a verified, permitted method.";
    }

    [RelayCommand]
    private void ScanUsb()
    {
        UsbPrinters.Clear();
        var found = _services.UsbDetector.DetectUsbPrinters();

        foreach (var printer in found)
        {
            UsbPrinters.Add(new EpsonUsbPrinterItem
            {
                Name = printer.Name,
                Vid = printer.VendorId,
                Pid = printer.ProductId,
                InterfaceNumber = printer.InterfaceNumber,
                DriverName = printer.DriverName,
                Service = printer.Service,
                MethodSummary = BuildMethodSummary(printer),
                IsWinUsb = printer.HasWinUsb,
                IsUsbPrint = printer.HasUsbPrint
            });
        }

        UsbStatus = found.Count == 0
            ? "No Epson USB devices detected."
            : $"Found {found.Count} Epson USB interface(s).";

        if (found.Count == 0 && Printer is not null)
        {
            UsbStatus = "No Epson USB devices detected — resetting requires a network connection or USB with Zadig.";
        }
    }

    [RelayCommand]
    private void TestUsb(EpsonUsbPrinterItem? printer)
    {
        if (printer is null)
        {
            return;
        }

        if (!printer.IsWinUsb)
        {
            UsbStatus = $"'{printer.Name}' is bound to '{printer.DriverName}' — use Zadig to bind it to WinUSB first (Cara 1), or the USBPRINT route (Cara 2).";
            return;
        }

        printer.Status = "Testing…";
        UsbStatus = $"Probing {printer.Name}…";

        var result = _services.D4Probe.Probe(printer.Vid, printer.Pid, printer.InterfaceNumber);

        printer.Status = result.Success ? "EPSON-CTRL OK ✓" : "D4 blocked";
        printer.StatusDetail = result.HexDump is null ? result.Message : $"{result.Message} · raw: {result.HexDump}";
        UsbStatus = result.Message;
    }

    private static string BuildMethodSummary(Infrastructure.Epson.EpsonUsbPrinter p)
    {
        var parts = new List<string>();
        parts.Add("SNMP — supported (network path, always preferred)");
        if (p.HasWinUsb)
        {
            parts.Add($"USB D4 Cara 1 — ready (interface {p.InterfaceNumber}, driver {p.DriverName})");
        }
        else if (p.HasUsbPrint)
        {
            parts.Add($"USB D4 Cara 1 — needs Zadig (driver {p.DriverName}); Cara 2 — USBPRINT native not implemented in this build");
        }
        else
        {
            parts.Add($"USB D4 — driver '{p.DriverName}' not supported by Cara 1 or Cara 2 in this build");
        }

        return string.Join("\n", parts);
    }

    [RelayCommand]
    private async Task DetectModelAsync()
    {
        ResetLog = new ObservableCollection<string>();
        ResetSummary = string.Empty;
        await RefreshDetectionAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task RefreshDetectionAndLogAsync()
    {
        ResetLog = new ObservableCollection<string>();
        ResetSummary = string.Empty;
        await RefreshDetectionAsync().ConfigureAwait(true);
        if (IsResetSupported)
        {
            await RecordAsync(
                "WasteInk.Read",
                ActivityResult.Success,
                $"Model: {ResetProfileName}; Serial: {SerialNumber}; Main: {MainWastePercent}%").ConfigureAwait(true);
        }
        else
        {
            await RecordAsync(
                "WasteInk.Read",
                ActivityResult.Unavailable,
                ResetProfileName).ConfigureAwait(true);
        }
    }

    [RelayCommand(CanExecute = nameof(CanReset))]
    private async Task ResetWasteInkAsync()
    {
        if (Printer is null || !CanReset || IsResetting)
        {
            return;
        }

        var confirm = MessageBox.Show(
            "This will send real EEPROM commands to the printer and permanently clear the waste ink counter.\n\n" +
            "The printer's physical pads must already be replaced/serviced.\n" +
            "The printer may require a power cycle afterwards.\n\n" +
            "Do you want to continue?",
            "Reset waste ink counter",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning) == MessageBoxResult.Yes;

        if (!confirm)
        {
            return;
        }

        IsResetting = true;
        ResetLog = new ObservableCollection<string>();
        ResetSummary = "Running…";

        try
        {
            var report = await _services.WasteInkResetter.ResetAsync(Printer, DryRun).ConfigureAwait(true);

            foreach (var line in report.Log)
            {
                ResetLog.Add(line);
            }

            ResetSummary = report.Success
                ? DryRun
                    ? $"Dry run OK — {report.BytesChanged} byte(s) would change. (mode: dry-run, nothing was written)"
                    : $"Reset complete — {report.BytesWritten} byte(s) written, counters verified at zero."
                : $"Reset failed: {report.Error}";

            await RecordAsync(
                "WasteInk.Reset",
                report.Success ? ActivityResult.Success : ActivityResult.Failure,
                $"DryRun={DryRun}; Written={report.BytesWritten}; Changed={report.BytesChanged}; Model={Printer.ModelName}",
                report.Success ? null : report.Error).ConfigureAwait(true);

            if (report.Success && !DryRun)
            {
                await RefreshDetectionAsync().ConfigureAwait(true);
            }
        }
        catch (Exception exception)
        {
            Log.Error(exception, "Waste ink reset failed for {Printer}.", Printer.Name);
            ResetSummary = "Reset failed: " + exception.Message;
            await RecordAsync(
                "WasteInk.Reset",
                ActivityResult.Failure,
                exception.Message,
                exception.Message).ConfigureAwait(true);
        }
        finally
        {
            IsResetting = false;
        }
    }

    [RelayCommand]
    private async Task ReadCounter()
    {
        if (Printer is null)
        {
            CounterMessage = "Select a printer first.";
            return;
        }

        IsBusy = true;

        try
        {
            var reading = _services.CounterReader.Read(Printer, Profile);

            CounterText = reading.IsSupported && reading.CounterValue is not null
                ? reading.CounterValue.Value.ToString()
                : "Unavailable";
            CounterMessage = reading.Message;

            await RecordAsync(
                "WasteInk.Read",
                reading.IsSupported ? ActivityResult.Success : ActivityResult.Unavailable,
                reading.Message,
                reading.IsSupported ? null : reading.Message).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            Log.Error(exception, "Waste ink counter read failed for {Printer}.", Printer.Name);
            CounterText = "Unavailable";
            CounterMessage = "The counter could not be read: " + exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task EvaluateEligibility()
    {
        if (Printer is null)
        {
            EligibilitySummary = "Select a printer first.";
            return;
        }

        IsBusy = true;

        try
        {
            var online = await IsOnlineAsync(Printer).ConfigureAwait(true);

            var result = _services.Eligibility.Evaluate(new ResetEligibilityRequest
            {
                ModelName = Printer.ModelName,
                PrinterOnline = online,
                PadInspectedAndServiced = PadInspected,
                OwnerAuthorised = OwnerAuthorised,
                MethodConfirmedByOperator = MethodConfirmed
            });

            HasEvaluated = true;
            IsEligible = result.IsEligible;
            EligibilityCode = result.Code;
            EligibilitySummary = result.Summary;
            EligibilityReasons = new ObservableCollection<string>(result.Reasons);

            await RecordAsync(
                "Reset.EligibilityCheck",
                result.IsEligible ? ActivityResult.Success : ActivityResult.Unavailable,
                $"{result.Code}: {result.Summary}",
                result.IsEligible ? null : string.Join("; ", result.Reasons)).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            Log.Error(exception, "Reset eligibility evaluation failed for {Printer}.", Printer.Name);
            EligibilitySummary = "The eligibility check failed: " + exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<bool> IsOnlineAsync(PrinterDevice printer)
    {
        var address = WebAdminAddressResolver.ExtractAddress(printer.IpAddress)
                      ?? WebAdminAddressResolver.ExtractAddress(printer.PortName);

        var spoolerOnline = !printer.WorkOffline && printer.Condition is not (PrinterCondition.Offline or PrinterCondition.Unknown);

        if (address is null)
        {
            return spoolerOnline;
        }

        var ping = await _services.Probe.PingAsync(address, _state.Settings.NetworkTimeoutMs).ConfigureAwait(true);
        return ping.IsReachable && spoolerOnline;
    }

    private async Task RecordAsync(string action, ActivityResult result, string details, string? error = null)
    {
        if (Printer is null)
        {
            return;
        }

        try
        {
            await _services.Activity.AddAsync(new ActivityRecord
            {
                PrinterName = Printer.Name,
                ModelName = Printer.ModelName,
                Action = action,
                Result = result,
                Details = details,
                Error = error
            }).ConfigureAwait(true);

            await _state.LoadActivityAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            Log.Warning(exception, "Could not record activity {Action}.", action);
        }
    }
}