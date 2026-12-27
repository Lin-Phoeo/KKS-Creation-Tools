using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

public static class SyntheticWave182
{
    public const string PluginSha256 = "bd82fe629cf273f6baa4dff30bc516ae2f70fcbf366cf3e3a3275848db80378d";
    public const int SampleRate = 48000;
    public const int SampleCount = SampleRate * 8;
    public const double Frequency = 660.0;

    public static byte[] Create()
    {
        using (var buffer = new MemoryStream())
        using (var writer = new BinaryWriter(buffer, Encoding.ASCII, true))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + SampleCount * 2);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(SampleRate);
            writer.Write(SampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(SampleCount * 2);
            for (int sample = 0; sample < SampleCount; sample++)
            {
                double edge = Math.Min(1.0, Math.Min(sample, SampleCount - 1 - sample) / 480.0);
                double value = 0.16 * edge * Math.Sin(2 * Math.PI * Frequency * sample / SampleRate);
                writer.Write((short)Math.Round(value * 32767));
            }
            writer.Flush();
            return buffer.ToArray();
        }
    }

    public static string Sha256(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
