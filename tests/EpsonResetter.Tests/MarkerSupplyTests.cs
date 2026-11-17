using EpsonResetter.Core.Models;

namespace EpsonResetter.Tests;

public sealed class MarkerSupplyTests
{
    [Theory]
    [InlineData(0, 100, 0)]
    [InlineData(50, 200, 25)]
    [InlineData(100, 100, 100)]
    [InlineData(150, 100, 100)]
    [InlineData(-1, 100, -1)]
    [InlineData(50, 0, -1)]
    public void ComputePercent_Handles_Edge_Cases(int level, int max, int expected)
    {
        Assert.Equal(expected, MarkerSupply.ComputePercent(level, max));
    }

    [Theory]
    [InlineData(new byte[] { 0x00 }, null)]
    [InlineData(new byte[] { 0x80 }, "low paper")]
    [InlineData(new byte[] { 0x40 }, "out of paper")]
    [InlineData(new byte[] { 0x20 }, "low toner")]
    [InlineData(new byte[] { 0x10 }, "no toner")]
    [InlineData(new byte[] { 0x08 }, "cover open")]
    [InlineData(new byte[] { 0x04 }, "paper jammed")]
    [InlineData(new byte[] { 0x02 }, "offline")]
    [InlineData(new byte[] { 0x01 }, "service requested")]
    [InlineData(new byte[] { 0x02, 0x00 }, "offline")]
    public void DecodeErrorFlags_Maps_Bits_To_Names(byte[] bits, string? expected)
    {
        Assert.Equal(expected, PrinterStats.DecodeErrorFlags(bits));
    }
}
