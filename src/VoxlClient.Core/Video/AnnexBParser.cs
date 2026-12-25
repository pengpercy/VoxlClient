using System.Buffers.Binary;

namespace VoxlClient.Core.Video;

public readonly record struct NalUnit(int Offset, int Length, byte NalType);

/// <summary>
/// Parses H.264 Annex-B byte streams (3-byte or 4-byte start codes),
/// extracts SPS/PPS parameter sets, and converts to AVCC (4-byte length-prefixed) format.
/// </summary>
public static class AnnexBParser
{
    public static void ParseNalUnits(ReadOnlySpan<byte> data, List<NalUnit> output)
    {
        output.Clear();
        var i = 0;
        var len = data.Length;

        while (i < len)
        {
            var startCodeLen = GetStartCodeLength(data, i);
            if (startCodeLen == 0)
            {
                i++;
                continue;
            }

            var nalStart = i + startCodeLen;
            var next = nalStart;
            while (next < len && GetStartCodeLength(data, next) == 0)
                next++;

            var nalLen = next - nalStart;
            if (nalLen > 0)
            {
                var nalType = (byte)(data[nalStart] & 0x1F);
                output.Add(new NalUnit(nalStart, nalLen, nalType));
            }

            i = next;
        }
    }

    public static bool TryExtractParameterSets(
        ReadOnlySpan<byte> annexB,
        out byte[]? sps,
        out byte[]? pps)
    {
        sps = null;
        pps = null;
        var units = new List<NalUnit>(8);
        ParseNalUnits(annexB, units);

        foreach (var unit in units)
        {
            if (unit.NalType == 7 && sps is null)
                sps = annexB.Slice(unit.Offset, unit.Length).ToArray();
            else if (unit.NalType == 8 && pps is null)
                pps = annexB.Slice(unit.Offset, unit.Length).ToArray();
        }

        return sps is not null && pps is not null;
    }

    /// <summary>
    /// Converts Annex-B NAL units into 4-byte big-endian length-prefixed AVCC format,
    /// skipping SPS (7), PPS (8), and AUD (9) NAL units for VideoToolbox sample buffers.
    /// </summary>
    public static int ConvertToAvcc(
        ReadOnlySpan<byte> annexB,
        List<NalUnit> units,
        ref byte[] destination)
    {
        var totalBytes = 0;
        foreach (var u in units)
        {
            if (u.NalType is 7 or 8 or 9)
                continue;
            totalBytes += 4 + u.Length;
        }

        if (totalBytes == 0)
            return 0;

        if (destination.Length < totalBytes)
            destination = new byte[Math.Max(totalBytes, destination.Length * 2)];

        var pos = 0;
        foreach (var u in units)
        {
            if (u.NalType is 7 or 8 or 9)
                continue;

            BinaryPrimitives.WriteUInt32BigEndian(destination.AsSpan(pos, 4), (uint)u.Length);
            pos += 4;
            annexB.Slice(u.Offset, u.Length).CopyTo(destination.AsSpan(pos, u.Length));
            pos += u.Length;
        }

        return pos;
    }

    private static int GetStartCodeLength(ReadOnlySpan<byte> data, int index)
    {
        if (index + 3 <= data.Length && data[index] == 0 && data[index + 1] == 0)
        {
            if (data[index + 2] == 1)
                return 3;
            if (index + 4 <= data.Length && data[index + 2] == 0 && data[index + 3] == 1)
                return 4;
        }

        return 0;
    }
}
