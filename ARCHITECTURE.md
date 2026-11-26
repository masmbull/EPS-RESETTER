# Architecture

## Overview

EPS-RESETTER is a Windows desktop utility for managing and maintaining Epson printers. It reads the Windows print subsystem (WMI), printer port configuration, and network information, presenting it in a single WPF application.

## Layers

### Core (`src/EpsonResetter.Core`)
- **Models**: `PrinterDevice`, `PrinterConnectionType`, `PrinterCondition`, `ActivityResult`, `ActivityRecord`
- **Services**: `IDiagnosticsService`, `IPrinterProvider`, `INetworkProbe`, `ISystemStatus`, `IPrinterMaintenanceService`, `IWebAdminLauncher`, `IDialogService`, `ISettingsStore`, `IActivityStore`, `IPrinterCacheStore`, `IWasteInkCounterReader`
- **Compatibility**: `ModelCompatibilityRegistry`, `ModelProfile`, `ResetEligibilityService`
- **WebAdmin**: `WebAdminAddressResolver`, `WebAdminUrlValidator`
- **Diagnostics**: `DiagnosticsService`
- **Settings**: `AppSettings`, `WebAdminSchemePreference`
- **WasteInk**: `RegistryBackedWasteInkCounterReader`, `ResetEligibilityService`

### Infrastructure (`src/EpsonResetter.Infrastructure`)
- **Printing**: `SpoolerPrinterProvider` (WMI-based)
- **Network**: `NetworkProbe` (ICMP, TCP)
- **Persistence**: `SqliteDatabase`, `SqliteActivityStore`, `SqlitePrinterCacheStore`, `SqliteSettingsStore`
- **Launching**: `WebAdminLauncher` (browser)
- **Maintenance**: `WindowsMaintenanceService` (printui.dll)
- **Logging**: Serilog configuration

### App (`src/EpsonResetter.App`)
- **Views**: WPF UserControls (DashboardView, PrintersView, PrinterDetailsView, DiagnosticsView, MaintenanceView, WasteInkView, HistoryView, SettingsView, LoginView, UsersView)
- **ViewModels**: MVVM view models using CommunityToolkit.Mvvm
- **Themes**: Colors.xaml, Controls.xaml, Icons.xaml
- **Services**: AppServices (composition root), IDialogService implementation
- **Converters**: BoolToVis, InverseBoolToVis, StringToVis, IconKey

## Design Principles

1. **No fabricated values** — All printer data comes from WMI, port config, or validated user input
2. **No reset execution** — The app reports eligibility only; never writes counters
3. **Interface-based services** — All hardware-dependent code is behind interfaces for testability
4. **Pure policy engine** — `ResetEligibilityService` never performs I/O
5. **Validated addresses** — `WebAdminAddressResolver` returns validated candidates and explicit warnings

## Data Flow

```
Windows Print Spooler (WMI)
  ↓
SpoolerPrinterProvider
  ↓
AppState (ObservableCollection<PrinterDevice>)
  ↓
ViewModels (filter, sort, compute)
  ↓
Views (WPF DataTemplates)
```

## Key Design Decisions

- `PrinterDevice` values always originate from the spooler, WMI, or validated user entry
- `ModelCompatibilityRegistry` is data-driven; adding a verified method requires a profile with documented method, authorization level, and verification date
- `ResetEligibilityService` is a pure policy engine — it never performs I/O and never resets anything
- `WebAdminAddressResolver` returns validated candidates and explicit warnings instead of guessing
- `RegistryBackedWasteInkCounterReader` returns "not supported" unless a verified reader exists for the model
- Administrator credentials are never requested or stored; URLs containing credentials are rejected
- TLS certificate validation is never disabled; Web Admin pages open in the system default browser
