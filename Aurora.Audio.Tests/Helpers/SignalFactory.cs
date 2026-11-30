namespace Aurora.Audio.Tests.Helpers;

public static class SignalFactory
{
    public static float[] Silence(int length = 2048) => new float[length];

    public static float[] Sine(float freq, int length, int sampleRate = 44100)
    {
        var s = new float[length];
        for (int i = 0; i < length; i++)
            s[i] = (float)Math.Sin(2.0 * Math.PI * freq * i / sampleRate);
        return s;
    }

    public static IEnumerable<float[]> PeriodicKickFrames(
        float bpm, int frameCount, int sampleRate = 44100, int frameSize = 512)
    {
        int samplesPerBeat = (int)(60f / bpm * sampleRate);
        for (int f = 0; f < frameCount; f++)
        {
            var frame = new float[frameSize];
            int frameStart = f * frameSize;
            for (int k = 0; k * samplesPerBeat < frameStart + frameSize; k++)
            {
                int kickPos = k * samplesPerBeat - frameStart;
                if (kickPos >= 0 && kickPos < frameSize)
                    frame[kickPos] = 0.8f;
            }
            yield return frame;
        }
    }

    public static DateTimeOffset FrameTime(int frameIndex, int hopSize = 512, int sampleRate = 44100)
        => DateTimeOffset.UnixEpoch.AddSeconds((double)frameIndex * hopSize / sampleRate);

    public static float[] WhiteNoise(int length, float amplitude = 0.5f, int seed = 42)
    {
        var rng = new Random(seed);
        var s = new float[length];
        for (int i = 0; i < length; i++)
            s[i] = (float)(rng.NextDouble() * 2 - 1) * amplitude;
        return s;
    }
}
