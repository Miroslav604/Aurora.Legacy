namespace Aurora.Dmx.Services;

using Aurora.Rig;
using Aurora.Dmx.Mapping;
using Aurora.Dmx.Model;

/// <summary>
/// Renders a <see cref="RigFrame"/> into a <see cref="DmxUniverse"/> by dispatching
/// each fixture to its registered <see cref="IDmxMapper"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Index-aligned dispatch:</b> Fixtures and frames are paired by index:
/// <c>rig.Fixtures[i]</c> always corresponds to <c>frame.FixtureFrames[i]</c>.
/// The loop iterates <c>Min(rig.Fixtures.Count, frame.FixtureFrames.Count)</c>
/// to handle any mismatch gracefully without throwing.
/// </para>
/// <para>
/// <b>Per-fixture isolation:</b> Each mapper call is wrapped in a try/catch. If a
/// mapper throws, the offending fixture's channels remain at zero (dark — set by
/// <see cref="DmxUniverse.Clear"/> at the top of each render call). The error is
/// logged once per fixture per session via <see cref="_faultedFixtureIndices"/>
/// to avoid log spam. Other fixtures continue rendering normally. Mapper exceptions
/// do not change <see cref="DmxServiceWorker"/> state — they are not hardware
/// failures.
/// </para>
/// <para>
/// <b>Hot path:</b> This method is called ~44 times per second. It allocates nothing.
/// The universe is always cleared first, ensuring that fixtures with missing mappers
/// or null payloads produce zero (dark) output rather than stale data.
/// </para>
/// </remarks>
internal sealed class DmxRenderer
{
    private readonly RigDefinition _rig;
    private readonly DmxMapperLibrary _mapperLibrary;
    private readonly Action<string>? _error;

    /// <summary>
    /// Indices of fixtures that have already faulted this session. Used to suppress
    /// repeated error log entries for the same mapper exception.
    /// </summary>
    private readonly HashSet<int> _faultedFixtureIndices = new();

    /// <summary>
    /// Initialises the renderer with the rig definition and mapper library that
    /// will be used for the lifetime of the DMX service.
    /// </summary>
    /// <param name="rig">
    /// The fixed rig definition. Provides fixture count, profile IDs, and start addresses.
    /// </param>
    /// <param name="mapperLibrary">
    /// Registry of <see cref="IDmxMapper"/> implementations keyed by profile ID.
    /// </param>
    /// <param name="error">
    /// Optional callback for error messages. Called at most once per faulting fixture
    /// per session to avoid log spam.
    /// </param>
    internal DmxRenderer(
        RigDefinition rig,
        DmxMapperLibrary mapperLibrary,
        Action<string>? error = null)
    {
        ArgumentNullException.ThrowIfNull(rig);
        ArgumentNullException.ThrowIfNull(mapperLibrary);

        _rig           = rig;
        _mapperLibrary = mapperLibrary;
        _error         = error;
    }

    /// <summary>
    /// Clears <paramref name="universe"/> and renders every fixture in the rig into it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The universe is always cleared first, regardless of whether <paramref name="frame"/>
    /// is null. A null frame produces an all-zero (blackout) output.
    /// </para>
    /// <para>
    /// Fixtures whose profile ID has no registered mapper are silently skipped — their
    /// channels remain at zero. Fixtures whose mapper throws are also silently skipped
    /// after logging the first exception for that fixture.
    /// </para>
    /// </remarks>
    /// <param name="universe">The render target to write channel bytes into.</param>
    /// <param name="frame">
    /// The latest rig frame, or null when no frame is available (e.g., before the first
    /// render tick or after a shutdown). Null produces blackout.
    /// </param>
    internal void Render(DmxUniverse universe, RigFrame? frame)
    {
        // Always clear first — ensures dark output for null frames, missing mappers,
        // and faulted fixtures, and prevents stale data from previous ticks.
        universe.Clear();

        if (frame is null)
            return;

        int count = Math.Min(_rig.Fixtures.Count, frame.FixtureFrames.Count);

        for (int i = 0; i < count; i++)
        {
            FixtureInstance fixture     = _rig.Fixtures[i];
            FixtureFrame    fixtureFrame = frame.FixtureFrames[i];

            IDmxMapper? mapper = _mapperLibrary.TryGet(fixture.ProfileId);
            if (mapper is null)
                continue;

            try
            {
                mapper.Map(fixture, fixtureFrame, universe);
            }
            catch (Exception ex)
            {
                // Log the first fault for each fixture index; suppress repeats to avoid spam.
                if (_faultedFixtureIndices.Add(i))
                {
                    _error?.Invoke(
                        $"[DMX] Mapper exception for fixture '{fixture.Name}' " +
                        $"(profile='{fixture.ProfileId}'): {ex.GetType().Name}: {ex.Message}. " +
                        $"Fixture will be dark. Further exceptions for this fixture are suppressed.");
                }
                // Continue — other fixtures are unaffected.
            }
        }
    }
}
