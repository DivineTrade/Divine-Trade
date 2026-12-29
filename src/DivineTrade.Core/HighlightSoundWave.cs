// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;

namespace DivineTrade.Core;

// The bundled sound is a short canonical 44-byte-header, 16-bit mono PCM WAV.
// Scale its samples in memory; no system mixer/volume changes or temp files.
public static class HighlightSoundWave
{
    public static byte[] WithVolume(byte[] wave, int percent)
    {
        ArgumentNullException.ThrowIfNull(wave);
        if (percent is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        if (wave.Length < 46 || wave.Length > 256*1024 || (wave.Length-44)%2 != 0 ||
            !wave.AsSpan(0,4).SequenceEqual("RIFF"u8) || !wave.AsSpan(8,8).SequenceEqual("WAVEfmt "u8) ||
            !wave.AsSpan(36,4).SequenceEqual("data"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(wave.AsSpan(4,4)) != wave.Length-8 ||
            BinaryPrimitives.ReadUInt32LittleEndian(wave.AsSpan(16,4)) != 16 ||
            BinaryPrimitives.ReadUInt16LittleEndian(wave.AsSpan(20,2)) != 1 ||
            BinaryPrimitives.ReadUInt16LittleEndian(wave.AsSpan(22,2)) != 1 ||
            BinaryPrimitives.ReadUInt32LittleEndian(wave.AsSpan(24,4)) != 44100 ||
            BinaryPrimitives.ReadUInt32LittleEndian(wave.AsSpan(28,4)) != 88200 ||
            BinaryPrimitives.ReadUInt16LittleEndian(wave.AsSpan(32,2)) != 2 ||
            BinaryPrimitives.ReadUInt16LittleEndian(wave.AsSpan(34,2)) != 16 ||
            BinaryPrimitives.ReadUInt32LittleEndian(wave.AsSpan(40,4)) != wave.Length-44)
            throw new InvalidDataException("Invalid bundled highlight sound.");
        var scaled = (byte[])wave.Clone();
        for (int i=44;i<scaled.Length;i+=2)
        {
            short sample=BinaryPrimitives.ReadInt16LittleEndian(scaled.AsSpan(i,2));
            BinaryPrimitives.WriteInt16LittleEndian(scaled.AsSpan(i,2),(short)(sample*percent/100));
        }
        return scaled;
    }
}
