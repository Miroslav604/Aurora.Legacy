using Aurora.Rig.Renderers;

namespace Aurora.Rig;

/// <summary>
/// Concrete implementation of <see cref="IRigService"/>.
/// Stateless with respect to show decisions. Mutable state is limited to the render-warning log.
/// Called on the UI/show timer thread — not thread-safe for concurrent Render calls.
/// </summary>
public sealed class RigService : IRigService
{
    private readonly IFixtureProfileStore          _profiles;
    private readonly Dictionary<FixtureFamily, IRigRenderer> _renderers;

    private IReadOnlyList<RigRenderWarning> _lastWarnings = [];
    private List<RigRenderWarning>          _warningBuffer = [];

    public RigDefinition CurrentRig { get; }
    public IReadOnlyList<RigRenderWarning> LastRenderWarnings => _lastWarnings;

    public RigService(RigDefinition rig, IFixtureProfileStore profileStore, IReadOnlyList<IRigRenderer> renderers)
    {
        CurrentRig  = rig;
        _profiles   = profileStore;
        _renderers  = renderers.ToDictionary(r => r.Family);
    }

    /// <summary>
    /// Creates a <see cref="RigService"/> with the default rig (or <paramref name="rig"/>, for a rig that differs
    /// from it — the tests render one that still has the retired Spider C) and every family renderer.
    /// </summary>
    public static RigService CreateDefault(RigDefinition? rig = null)
    {
        var store = new FixtureProfileStore();
        rig ??= RigDefinition.CreateDefaultRig();
        var renderers = new IRigRenderer[]
        {
            new WashRenderer(),
            new SpotRenderer(),
            new SpiderRenderer(),
            new LaserRenderer(),
            new AtmosphereRenderer(),
            new PixelBarRenderer(),
        };
        return new RigService(rig, store, renderers);
    }

    /// <summary>
    /// Produces one <see cref="FixtureFrame"/> per fixture in <see cref="CurrentRig"/>.
    /// Fixtures with missing profiles, missing intents, unknown families, or renderer
    /// exceptions produce dark frames and are logged in <see cref="LastRenderWarnings"/>.
    /// </summary>
    public RigFrame Render(RigIntent intent)
    {
        _warningBuffer.Clear();
        var frames   = new List<FixtureFrame>(CurrentRig.Fixtures.Count);
        var context  = new RigRenderContext { Now = intent.ProducedAt, Rig = CurrentRig };

        foreach (var fixture in CurrentRig.Fixtures)
        {
            frames.Add(RenderOne(fixture, intent, context, _warningBuffer));
        }

        _lastWarnings = _warningBuffer;
        return new RigFrame
        {
            Sequence     = intent.Sequence,
            ProducedAt   = intent.ProducedAt,
            FixtureFrames = frames,
        };
    }

    private FixtureFrame RenderOne(
        FixtureInstance          fixture,
        RigIntent                intent,
        RigRenderContext         context,
        List<RigRenderWarning>   warnings)
    {
        if (!intent.Fixtures.TryGetValue(fixture.Id, out var fixtureIntent))
        {
            // Aurora.Show emits an entry for every fixture, including its all-dark failure intent,
            // so an absent entry means the intent was built wrong. Dark plus a warning, never silent.
            warnings.Add(new(fixture.Id, fixture.ProfileId,
                $"No intent for fixture '{fixture.Name}'; darkened."));
            return Dark(fixture.Id);
        }

        if (!_profiles.TryGetProfile(fixture.ProfileId, out var profile))
        {
            warnings.Add(new(fixture.Id, fixture.ProfileId,
                $"ProfileId '{fixture.ProfileId}' not registered; fixture '{fixture.Name}' darkened."));
            return Dark(fixture.Id);
        }

        if (!_renderers.TryGetValue(profile.Family, out var renderer))
        {
            warnings.Add(new(fixture.Id, fixture.ProfileId,
                $"No renderer for FixtureFamily.{profile.Family}; fixture '{fixture.Name}' darkened."));
            return Dark(fixture.Id);
        }

        try
        {
            return renderer.Render(fixture, profile, fixtureIntent, context);
        }
        catch (Exception ex)
        {
            warnings.Add(new(fixture.Id, fixture.ProfileId,
                $"Renderer threw for fixture '{fixture.Name}': {ex.Message}; darkened."));
            return Dark(fixture.Id);
        }
    }

    private static FixtureFrame Dark(Guid id) =>
        new() { FixtureId = id, Dimmer = 0f, Strobe = 0f, Payload = null };
}
