using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.Core.Tests;

// Cohérence C / C# : les positions vérifiées par les static_assert de smd_protocol.h
// doivent être celles des structures C#, et les constantes doivent être identiques.
public partial class ProtocolLayoutTests
{
    private static readonly string Header = File.ReadAllText(TestPaths.Asset("smd_protocol.h"));

    [Fact]
    public void Offsets_match_the_C_header()
    {
        MatchCollection asserts = OffsetAssertRegex().Matches(Header);
        Assert.True(asserts.Count >= 15, "static_assert offsetof introuvables dans smd_protocol.h");
        foreach (Match m in asserts)
        {
            Type type = m.Groups["type"].Value switch
            {
                "SmdHeader" => typeof(SmdHeader),
                "SmdSlot" => typeof(SmdSlot),
                "SmdReaderSlot" => typeof(SmdReaderSlot),
                string other => throw new InvalidOperationException(other),
            };
            string field = char.ToUpperInvariant(m.Groups["field"].Value[0]) + m.Groups["field"].Value[1..];
            int expected = int.Parse(m.Groups["offset"].Value, CultureInfo.InvariantCulture);
            Assert.Equal(expected, (int)Marshal.OffsetOf(type, field));
        }
    }

    [Theory]
    [InlineData("SMD_MAGIC", FrameRingLayout.Magic)]
    [InlineData("SMD_PROTOCOL_MAJOR", FrameRingLayout.ProtocolMajor)]
    [InlineData("SMD_PROTOCOL_MINOR", FrameRingLayout.ProtocolMinor)]
    [InlineData("SMD_WIDTH", FrameRingLayout.Width)]
    [InlineData("SMD_HEIGHT", FrameRingLayout.Height)]
    [InlineData("SMD_FOURCC_NV12", FrameRingLayout.FourCcNv12)]
    [InlineData("SMD_HEADER_SIZE", FrameRingLayout.HeaderSize)]
    [InlineData("SMD_SLOT_COUNT", FrameRingLayout.SlotCount)]
    [InlineData("SMD_READER_COUNT", FrameRingLayout.ReaderCount)]
    [InlineData("SMD_FRAME_SIZE", FrameRingLayout.FrameSize)]
    [InlineData("SMD_STALE_MS", FrameRingLayout.StaleMs)]
    [InlineData("SMD_READER_EXPIRY_MS", FrameRingLayout.ReaderExpiryMs)]
    [InlineData("SMD_READERS_LOST_MS", FrameRingLayout.ReadersLostMs)]
    [InlineData("SMD_OFFSET_SLOTS", FrameRingLayout.OffsetSlots)]
    [InlineData("SMD_OFFSET_READERS", FrameRingLayout.OffsetReaders)]
    public void Constants_match_the_C_header(string name, long expected)
    {
        Match m = Regex.Match(Header, $@"#define\s+{name}\s+(0x[0-9A-Fa-f]+|\d+)u?\b");
        Assert.True(m.Success, name);
        string raw = m.Groups[1].Value;
        long value = raw.StartsWith("0x", StringComparison.Ordinal)
            ? long.Parse(raw[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            : long.Parse(raw, CultureInfo.InvariantCulture);
        Assert.Equal(expected, value);
    }

    [Fact]
    public void Shared_name_matches()
    {
        Assert.Contains(@"L""Local\\ShareMyDesktop.Frames.v1""", Header, StringComparison.Ordinal);
        Assert.Equal(@"Local\ShareMyDesktop.Frames.v1", FrameRingLayout.SharedName);
    }

    [Fact]
    public void Total_size_is_contract_value() => Assert.Equal(4_151_296, FrameRingLayout.TotalSize);

    [GeneratedRegex(@"offsetof\((?<type>Smd\w+),\s*(?<field>\w+)\)\s*==\s*(?<offset>\d+)")]
    private static partial Regex OffsetAssertRegex();
}
