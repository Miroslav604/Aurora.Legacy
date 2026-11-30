namespace Aurora.UI.Controls.Rig;

internal sealed class SparkleLayout
{
    internal readonly record struct SparkleData(
        float Dy,
        float Size, float PeakOpacity, float Duration, float BeginTime,
        bool Colored,
        float DriftPhase);

    private const int ReflectionCount = 100;

    // Half-width of the reflection rectangle — sparkles bounce between -HalfWidth and +HalfWidth.
    internal float HalfWidth { get; }

    internal IReadOnlyList<SparkleData> Sparkles { get; }

    private static SparkleLayout? s_instance;
    internal static SparkleLayout GetOrCreate(float stageWidth)
    {
        if (s_instance is null || s_instance.HalfWidth == 0)
            s_instance = Create(stageWidth);
        return s_instance;
    }

    private SparkleLayout(SparkleData[] sparkles, float halfWidth)
    {
        Sparkles  = sparkles;
        HalfWidth = halfWidth;
    }

    private static SparkleLayout Create(float stageWidth)
    {
        var   rng      = new Random();
        float halfW    = stageWidth / 2f;
        float stagger  = 2.5f / ReflectionCount;
        var   sparkles = new SparkleData[ReflectionCount];

        for (int i = 0; i < ReflectionCount; i++)
        {
            // All reflections go downward only — ball is the ceiling.
            float dy     = (float)(rng.NextDouble() * 1200.0);
            float size   = (float)(2.5 + rng.NextDouble() * 3.5);
            float peakOp = (float)(0.4 + rng.NextDouble() * 0.4);
            float dur    = (float)(1.2 + rng.NextDouble() * 1.0);
            float begin  = i * stagger;
            bool  colored = rng.NextDouble() < 0.4;
            float phase  = (float)rng.NextDouble();

            sparkles[i] = new SparkleData(dy, size, peakOp, dur, begin, colored, phase);
        }

        return new SparkleLayout(sparkles, halfW);
    }
}
