using CommunityToolkit.Mvvm.ComponentModel;

namespace EpsonResetter.App.ViewModels;

public sealed partial class EpsonUsbPrinterItem : ObservableObject
{
    public string Name { get; set; } = string.Empty;

    public string Vid { get; set; } = string.Empty;

    public string Pid { get; set; } = string.Empty;

    public int? InterfaceNumber { get; set; }

    public string DriverName { get; set; } = string.Empty;

    public string Service { get; set; } = string.Empty;

    public string MethodSummary { get; set; } = string.Empty;

    public bool IsWinUsb { get; set; }

    public bool IsUsbPrint { get; set; }

    [ObservableProperty]
    private string _status = "Not tested";

    [ObservableProperty]
    private string _statusDetail = string.Empty;
}
