using LibUsbDotNet;
using LibUsbDotNet.LibUsb;
using LibUsbDotNet.Main;

namespace EpsonResetter.Infrastructure.Epson;

/// <summary>
/// Attempts to communicate with an Epson printer over its EPSON-CTRL USB channel (IEEE 1284.4 D4).
/// The vendor-specific interface (class 0xFF) carries the command frames.
/// This path requires the vendor interface to be bound to WinUSB/libusb (Cara 1).
/// </summary>
public sealed class EpsonD4Probe
{
    public sealed record ProbeResult(bool Success, string Message, string? HexDump, int? ClaimedInterface);

    public ProbeResult Probe(string vid, string pid, int? requestedInterfaceIndex)
    {
        if (string.IsNullOrWhiteSpace(vid) || string.IsNullOrWhiteSpace(pid))
        {
            return new ProbeResult(false, "Vendor/Product ID could not be determined.", null, null);
        }

        if (!int.TryParse(vid, System.Globalization.NumberStyles.HexNumber, null, out var vendorId)
            || !int.TryParse(pid, System.Globalization.NumberStyles.HexNumber, null, out var productId))
        {
            return new ProbeResult(false, $"Invalid VID/PID: {vid} {pid}", null, null);
        }

        try
        {
            using var context = new UsbContext();
            var devices = context.List();

            IUsbDevice? match = null;
            foreach (var device in devices)
            {
                if (device.VendorId == (ushort)vendorId && device.ProductId == (ushort)productId)
                {
                    match = device;
                    break;
                }
            }

            if (match is null)
            {
                return new ProbeResult(false, "Printer not enumerated by libusb. Bind the EPSON Utility interface to WinUSB/libusb with Zadig (Cara 1).", null, null);
            }

            try
            {
                match.Open();
            }
            catch (Exception exception)
            {
                return new ProbeResult(false, "USB access refused: " + exception.Message + " (Zadig needed — Cara 1)", null, null);
            }

            var candidate = requestedInterfaceIndex ?? 1;

            try
            {
                if (!match.ClaimInterface(candidate))
                {
                    return new ProbeResult(false, $"Interface {candidate} could not be claimed. Another driver owns it (USBPRINT route — Cara 2).", null, null);
                }
            }
            catch (Exception exception)
            {
                return new ProbeResult(false, $"Interface {candidate} could not be claimed: {exception.Message}", null, null);
            }

            var outcome = TrySendIdentity(match, candidate);

            try
            {
                match.ReleaseInterface(candidate);
                match.Close();
            }
            catch
            {
                // Best effort cleanup.
            }

            return outcome;
        }
        catch (Exception exception)
        {
            return new ProbeResult(false, "USB access failed: " + exception.Message, null, null);
        }
    }

    private static ProbeResult TrySendIdentity(IUsbDevice device, int interfaceIndex)
    {
        // EPSON-CTRL identity probe ("ii" command per the open-source reference):
        //   || + len(command-block) as 16-bit LE + 0x69 0x69 0x02 00 01 01
        var frame = new byte[] { 0x7C, 0x7C, 0x06, 0x00, 0x69, 0x69, 0x02, 0x00, 0x01, 0x01 };

        try
        {
            var writer = device.OpenEndpointWriter(WriteEndpointID.Ep02, EndpointType.Bulk);
            var writeError = writer.Write(frame, 1000, out var bytesWritten);
            if (writeError != Error.Success || bytesWritten != frame.Length)
            {
                return new ProbeResult(false, $"Identity probe could not be written (error {writeError}).", frame.ToHex(), interfaceIndex);
            }

            var reader = device.OpenEndpointReader(ReadEndpointID.Ep02, 512, EndpointType.Bulk);
            var buffer = new byte[512];
            var readError = reader.Read(buffer, 1500, out var count);
            if (readError != Error.Success)
            {
                return new ProbeResult(false, $"Identity probe written, but no reply (error {readError}).", frame.ToHex(), interfaceIndex);
            }

            return new ProbeResult(
                true,
                $"EPSON-CTRL answered on interface {interfaceIndex}.",
                buffer.Take(count).ToArray().ToHex(),
                interfaceIndex);
        }
        catch (Exception exception)
        {
            return new ProbeResult(false, "Endpoint access failed: " + exception.Message, frame.ToHex(), interfaceIndex);
        }
    }
}

internal static class D4Hex
{
    public static string ToHex(this byte[] bytes) =>
        string.Concat(bytes.Select(b => $"{b:X2}"));
}
