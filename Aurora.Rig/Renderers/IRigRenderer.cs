namespace Aurora.Rig;

/// <summary>
/// Contract for per-fixture-family rendering. Each implementation converts
/// <see cref="FixtureIntent"/> into a <see cref="FixtureFrame"/> containing a
/// family-specific <see cref="FixturePayload"/>. Renderers are stateless — they must
/// not retain state between calls.
/// </summary>
public interface IRigRenderer
{
    FixtureFamily Family { get; }

    FixtureFrame Render(
        FixtureInstance fixture,
        FixtureProfile  profile,
        FixtureIntent   intent,
        RigRenderContext context);
}
