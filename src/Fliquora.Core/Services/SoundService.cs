using System;
using System.IO;
using System.Media;

namespace Fliquora.Core.Services;

public static class SoundService
{
    private static readonly byte[]? _tickWav;
    private static readonly byte[]? _successWav;
    private static readonly byte[]? _cancelWav;

    public static bool SoundEnabled { get; set; } = true;

    static SoundService()
    {
        try
        {
            _tickWav = GenerateTickWav(frequency: 1800, durationMs: 14);
            _successWav = GenerateSuccessChime();
            _cancelWav = GenerateTickWav(frequency: 500, durationMs: 25);
        }
        catch { }
    }

    public static void PlayTick()
    {
        if (!SoundEnabled || _tickWav == null) return;
        PlayWavAsync(_tickWav);
    }

    public static void PlaySuccess()
    {
        if (!SoundEnabled || _successWav == null) return;
        PlayWavAsync(_successWav);
    }

    public static void PlayCancel()
    {
        if (!SoundEnabled || _cancelWav == null) return;
        PlayWavAsync(_cancelWav);
    }

    private static void PlayWavAsync(byte[] wavBytes)
    {
        try
        {
            using var ms = new MemoryStream(wavBytes);
            using var player = new SoundPlayer(ms);
            player.Play();
        }
        catch { }
    }

    private static byte[] GenerateTickWav(double frequency, int durationMs)
    {
        int sampleRate = 44100;
        int numSamples = (sampleRate * durationMs) / 1000;
        short[] samples = new short[numSamples];

        for (int i = 0; i < numSamples; i++)
        {
            double t = (double)i / sampleRate;
            double envelope = Math.Exp(-12.0 * i / numSamples);
            double wave = Math.Sin(2.0 * Math.PI * frequency * t);
            samples[i] = (short)(wave * envelope * 12000.0);
        }

        return CreateWavHeader(samples, sampleRate);
    }

    private static byte[] GenerateSuccessChime()
    {
        int sampleRate = 44100;
        int durationMs = 120;
        int numSamples = (sampleRate * durationMs) / 1000;
        short[] samples = new short[numSamples];

        for (int i = 0; i < numSamples; i++)
        {
            double t = (double)i / sampleRate;
            double envelope = Math.Exp(-7.0 * i / numSamples);
            double wave = 0.6 * Math.Sin(2.0 * Math.PI * 1318.5 * t) + 0.4 * Math.Sin(2.0 * Math.PI * 1760.0 * t);
            samples[i] = (short)(wave * envelope * 14000.0);
        }

        return CreateWavHeader(samples, sampleRate);
    }

    private static byte[] CreateWavHeader(short[] samples, int sampleRate)
    {
        int subChunk2Size = samples.Length * sizeof(short);
        int chunkSize = 36 + subChunk2Size;

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        bw.Write(new char[] { 'R', 'I', 'F', 'F' });
        bw.Write(chunkSize);
        bw.Write(new char[] { 'W', 'A', 'V', 'E' });
        bw.Write(new char[] { 'f', 'm', 't', ' ' });
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write(new char[] { 'd', 'a', 't', 'a' });
        bw.Write(subChunk2Size);

        foreach (var sample in samples)
        {
            bw.Write(sample);
        }

        return ms.ToArray();
    }
}

