namespace EpsonResetter.Core.Models;

/// <summary>Known-supported Epson waste-ink reset profile (same family of data used by open-source tools).</summary>
public sealed class EpsonResetProfile
{
    public string Name { get; init; } = string.Empty;

    /// <summary>Substring aliases used to match a printer's sysDescr, lower-case.</summary>
    public string[] Matchers { get; init; } = Array.Empty<string>();

    public byte ReadKeyLow { get; init; }

    public byte ReadKeyHigh { get; init; }

    public string WriteKey { get; init; } = string.Empty;

    /// <summary>Raw EEPROM addresses that make up the primary (1st) waste ink counter, little-endian order as used by the printer.</summary>
    public int[] WasteCounterOids { get; init; } = { 48, 49, 47 };

    /// <summary>Raw EEPROM addresses that make up the secondary (borderless / maintenance box) counter. Empty when unsupported.</summary>
    public int[] BorderlessCounterOids { get; init; } = { };

    /// <summary>Raw EEPROM addresses for total pages / stats display only.</summary>
    public int[] TotalPageOids { get; init; } = { };

    /// <summary>Addresses to zero and their maintenance-level partner (e.g. 94), includes everything that must be written for the family.</summary>
    public IReadOnlyDictionary<int, int> ResetBytes { get; init; } = new Dictionary<int, int>();

    /// <summary>Optional completion mask applied once after the counter bytes, e.g. {0x100, 0xFE} clears bit 0 only.</summary>
    public IReadOnlyDictionary<int, int> CommitMask { get; init; } = new Dictionary<int, int>();

    /// <summary>Seconds between SNMP requests during a reset; some firmwares drop agents after a burst.</summary>
    public int InterRequestDelayMs { get; init; } = 60;

    public static EpsonResetProfile? Detect(string? sysDescr)
    {
        if (string.IsNullOrWhiteSpace(sysDescr))
        {
            return null;
        }

        var text = sysDescr.ToLowerInvariant();

        foreach (var profile in Supported)
        {
            if (profile.Matchers.Any(matcher => text.Contains(matcher, StringComparison.OrdinalIgnoreCase)))
            {
                return profile;
            }
        }

        return null;
    }

    public static IReadOnlyList<EpsonResetProfile> Supported { get; } = new EpsonResetProfile[]
    {
        new()
        {
            Name = "ET-2812 / ET-2814 (L3250 close) with waste_reset_commit",
            Matchers = new[] { "et-2812", "et-2814", "et-2816", "et-2818" },
            ReadKeyLow = 74, ReadKeyHigh = 54, WriteKey = "Maribaya",
            WasteCounterOids = new[] { 48, 49, 47 },
            BorderlessCounterOids = new[] { 50, 51, 47 },
            ResetBytes = new Dictionary<int, int>
            {
                [48] = 0, [49] = 0, [47] = 0,
                [52] = 0, [53] = 0,
                [54] = 94,
                [50] = 0, [51] = 0,
                [55] = 94,
                [28] = 0
            },
            CommitMask = new Dictionary<int, int> { [0x100] = 0xFE }
        },
        new()
        {
            Name = "ET-2800 / ET-2801 / ET-2803 / ET-2805 / ET-2810 family (same as L3250/L3260)",
            Matchers = new[]
            {
                "et-2800", "et-2801", "et-2803", "et-2805", "et-2810", "et-2815",
                "et-2820", "et-2825", "et-2850", "et-2851", "et-2852", "et-2855", "et-2856",
                "et-4800", "et-4830",
                "l3250", "l3260", "l3251", "l5290", "l3270", "l3272", "l3273",
                "et-2860", "et-2861", "et-2862", "et-2865"
            },
            ReadKeyLow = 74, ReadKeyHigh = 54, WriteKey = "Maribaya",
            WasteCounterOids = new[] { 48, 49, 47 },
            BorderlessCounterOids = new[] { 50, 51, 47 },
            ResetBytes = new Dictionary<int, int>
            {
                [48] = 0, [49] = 0, [47] = 0,
                [52] = 0, [53] = 0,
                [54] = 94,
                [50] = 0, [51] = 0,
                [55] = 94,
                [28] = 0
            }
        },
        new()
        {
            Name = "ET-2750 / ET-2751 / ET-2760 / L4150 / L4160 family",
            Matchers = new[] { "et-2750", "et-2751", "et-2760", "l4150", "l4160", "l4162", "l4164", "l4168", "et-2700", "et-2701", "et-2703" },
            ReadKeyLow = 73, ReadKeyHigh = 8, WriteKey = "Arantifo",
            WasteCounterOids = new[] { 48, 49, 47 },
            BorderlessCounterOids = new[] { 50, 51, 47 },
            ResetBytes = new Dictionary<int, int>
            {
                [48] = 0, [49] = 0, [47] = 0,
                [52] = 0, [53] = 0,
                [54] = 94,
                [50] = 0, [51] = 0,
                [55] = 94,
                [28] = 0
            }
        },
        new()
        {
            Name = "ET-2600 / ET-2650 / L3050 / L3060 / L405 family",
            Matchers = new[] { "et-2600", "et-2650", "l3050", "l3060", "l355", "l365", "l366", "l405" },
            ReadKeyLow = 130, ReadKeyHigh = 2, WriteKey = "Gerbera*",
            WasteCounterOids = new[] { 24, 25, 30 },
            BorderlessCounterOids = new[] { 26, 27, 34 },
            ResetBytes = new Dictionary<int, int>
            {
                [24] = 0, [25] = 0, [30] = 0,
                [26] = 0, [27] = 0, [34] = 0,
                [28] = 0, [29] = 0,
                [46] = 94, [47] = 94,
                [49] = 0
            }
        },
        new()
        {
            Name = "L386",
            Matchers = new[] { "l386" },
            ReadKeyLow = 16, ReadKeyHigh = 8, WriteKey = "Sinabung",
            WasteCounterOids = new[] { 24, 25, 30 },
            BorderlessCounterOids = new[] { 26, 27, 34 },
            ResetBytes = new Dictionary<int, int>
            {
                [24] = 0, [25] = 0, [30] = 0,
                [26] = 0, [27] = 0, [34] = 0,
                [28] = 0, [29] = 0,
                [46] = 94, [47] = 94,
                [49] = 0
            }
        },
        new()
        {
            Name = "XP-315 family",
            Matchers = new[] { "xp-315", "xp-312", "xp-313", "xp-320", "xp-325", "xp-342", "xp-345" },
            ReadKeyLow = 129, ReadKeyHigh = 8, WriteKey = "Wakatobi",
            WasteCounterOids = new[] { 24, 25 },
            BorderlessCounterOids = new[] { 26, 27 },
            ResetBytes = new Dictionary<int, int>
            {
                [24] = 0, [25] = 0,
                [30] = 0,
                [28] = 0, [29] = 0,
                [46] = 94,
                [26] = 0, [27] = 0,
                [34] = 0,
                [47] = 94,
                [49] = 0
            }
        },
        new()
        {
            Name = "WF-7520 / WF-7525 (same as WF-7510/7515)",
            Matchers = new[] { "wf-7525", "wf-7520", "wf-7515", "wf-7510" },
            ReadKeyLow = 101, ReadKeyHigh = 0, WriteKey = "Sasanqua",
            WasteCounterOids = new[] { 20, 21, 59 },
            BorderlessCounterOids = new[] { 22, 23, 59 },
            ResetBytes = new Dictionary<int, int>
            {
                [20] = 0, [21] = 0, [22] = 0, [23] = 0,
                [24] = 0, [25] = 0,
                [59] = 0,
                [60] = 94, [61] = 94
            }
        }
    };
}
