using EpsonResetter.Core.Models;
using EpsonResetter.Infrastructure.Epson;

namespace EpsonResetter.Tests;

public sealed class EpsonResetTests
{
    private static EpsonResetProfile L386 { get; } = EpsonResetProfile.Detect("ET-2800")!;

    [Fact]
    public void Detect_Returns_Supported_Models()
    {
        Assert.NotNull(EpsonResetProfile.Detect("ET-2800"));
        Assert.NotNull(EpsonResetProfile.Detect("EPSON ET-2850 Series"));
        Assert.NotNull(EpsonResetProfile.Detect("L3250"));
        Assert.NotNull(EpsonResetProfile.Detect("XP-315"));
        Assert.Null(EpsonResetProfile.Detect("HP LaserJet Pro MFP M428fdw"));
        Assert.Null(EpsonResetProfile.Detect("EPSON LQ-630"));
    }

    [Fact]
    public void Detect_Prefers_Milestone_Commit_Profile()
    {
        var et2814 = EpsonResetProfile.Detect("ET-2814");
        Assert.NotNull(et2814);
        Assert.Equal("Maribaya", et2814!.WriteKey);
        Assert.True(et2814.CommitMask.Count > 0);
    }

    [Fact]
    public void Read_Oid_Matches_Reference_Implementation()
    {
        var l386 = EpsonResetProfile.Detect("L386");

        var oid = EpsonWasteInkResetter.BuildReadOid(24, l386!);

        // From the reference implementation (epson_print_conf):
        //   payload = [read_key[0], read_key[1], ord('A'), ~ord('A') & 0xff,
        //              (ord('A') >> 1 & 0x7f) | (ord('A') << 7 & 0x80), oid, msb]
        //   cmd = [124, 124, len(payload), 0, ...payload]
        Assert.Equal(
            "1.3.6.1.4.1.1248.1.2.2.44.1.1.2.1.124.124.7.0.16.8.65.190.160.24.0",
            oid);
    }

    [Fact]
    public void Write_Oid_Matches_Reference_Implementation()
    {
        var l386 = EpsonResetProfile.Detect("L386");

        var oid = EpsonWasteInkResetter.BuildWriteOid(24, 0x00, l386!);

        // write_key "Sinabung" +1 per byte: 84 106 111 98 99 118 111 104
        Assert.Equal(
            "1.3.6.1.4.1.1248.1.2.2.44.1.1.2.1.124.124.16.0.16.8.66.189.33.24.0.0.84.106.111.98.99.118.111.104",
            oid);
    }

    [Fact]
    public void Write_Oid_Contains_All_Segments_For_Et2800()
    {
        var et2800 = EpsonResetProfile.Detect("ET-2800");

        var oid = EpsonWasteInkResetter.BuildWriteOid(48, 0x00, et2800!);

        // read=74,54 ; write="Maribaya" +1: M(77+1=78) a(97+1=98) r(114+1=115)
        //   i(105+1=106) b(98+1=99) a(97+1=98) y(121+1=122) a(97+1=98)
        Assert.Equal(
            "1.3.6.1.4.1.1248.1.2.2.44.1.1.2.1.124.124.16.0.74.54.66.189.33.48.0.0.78.98.115.106.99.98.122.98",
            oid);
    }

    [Fact]
    public void Oid_Length_Matches_Payload()
    {
        var et2800 = EpsonResetProfile.Detect("ET-2800")!;
        var oid = EpsonWasteInkResetter.BuildWriteOid(48, 0x5E, et2800);

        // frame = 124,124, len_lo,len_hi, payload[16] → segments after prefix (14 segs):
        // 14* 15:'124', 16:'124', 17:'16' (payload length low), 18:'0' (high)
        var segments = oid.Split('.');
        Assert.Equal("16", segments[17]);
        Assert.Equal("0", segments[18]);
    }
}
