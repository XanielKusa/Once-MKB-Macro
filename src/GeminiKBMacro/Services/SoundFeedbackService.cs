using System.IO;
using System.Media;

namespace GeminiKBMacro.Services;

/// <summary>
/// Generates and plays crisp, short in-memory PCM WAV audio cues when toggling the spammer.
/// </summary>
public sealed class SoundFeedbackService : ISoundFeedbackService
{
    private readonly byte[] _startWav;
    private readonly byte[] _stopWav;
    private readonly byte[] _emergencyWav;

    public SoundFeedbackService()
    {
        _startWav = BuildToneWav([(880, 60)]);
        _stopWav = BuildToneWav([(520, 70)]);
        _emergencyWav = BuildToneWav([(660, 45), (0, 20), (440, 65)]);
    }

    public void PlayStartCue() => PlayWavAsync(_startWav);
    public void PlayStopCue() => PlayWavAsync(_stopWav);
    public void PlayEmergencyStopCue() => PlayWavAsync(_emergencyWav);

    private static void PlayWavAsync(byte[] wavBytes)
    {
        _ = Task.Run(() =>
        {
            try
            {
                using var stream = new MemoryStream(wavBytes, writable: false);
                using var player = new SoundPlayer(stream);
                player.PlaySync();
            }
            catch
            {
                // Ignore missing or busy audio devices so sound feedback never crashes the app.
            }
        });
    }

    private static byte[] BuildToneWav((double FrequencyHz, int DurationMs)[] segments)
    {
        const int sampleRate = 44_100;
        const short channels = 1;
        const short bitsPerSample = 16;
        const double amplitude = 0.18 * short.MaxValue;

        var totalSamples = 0;
        foreach (var (_, durationMs) in segments)
        {
            totalSamples += (sampleRate * durationMs) / 1000;
        }

        var dataBytes = totalSamples * channels * (bitsPerSample / 8);
        using var ms = new MemoryStream(44 + dataBytes);
        using var writer = new BinaryWriter(ms);

        // RIFF WAVE header
        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * (bitsPerSample / 8));
        writer.Write((short)(channels * (bitsPerSample / 8)));
        writer.Write(bitsPerSample);
        writer.Write("data"u8);
        writer.Write(dataBytes);

        foreach (var (freqHz, durationMs) in segments)
        {
            var sampleCount = (sampleRate * durationMs) / 1000;
            var fadeSamples = Math.Max(1, Math.Min(sampleCount / 5, (sampleRate * 8) / 1000));

            for (var i = 0; i < sampleCount; i++)
            {
                if (freqHz <= 0)
                {
                    writer.Write((short)0);
                    continue;
                }

                var env = 1.0;
                if (i < fadeSamples)
                {
                    env = (double)i / fadeSamples;
                }
                else if (i >= sampleCount - fadeSamples)
                {
                    env = (double)(sampleCount - 1 - i) / fadeSamples;
                }

                var sample = Math.Sin(2.0 * Math.PI * freqHz * i / sampleRate) * amplitude * env;
                writer.Write((short)sample);
            }
        }

        writer.Flush();
        return ms.ToArray();
    }
}
