using Aurora.UI.Controls.Rig;

namespace Aurora.UI.Tests;

/// <summary>
/// Regression coverage for the Channels ↔ Color handoff gate in
/// <see cref="BeamEditor.ExpectedRawChannelCount"/>. This is the one piece of the fix for the
/// Channels/Color drift bug that is a pure function reachable without a live, XAML-initialized
/// <see cref="BeamEditor"/> instance — see that method's remarks for why the rest of the fix
/// (<c>PushIntent</c>'s passthrough branch, the snapshot capture in <c>ReadIntentValues</c>/
/// <c>ReadFrameValues</c>, and the edit handlers that clear or patch it) has no test seam in this
/// codebase's existing test architecture, which has never instantiated a WinUI UserControl
/// directly (only pure logic siblings like <see cref="EmitterPreview"/> and
/// <c>Aurora.Rig.ColorMath</c> are unit-tested).
/// <para>
/// What this gate protects: <c>PushIntent</c> only re-emits a captured raw byte array verbatim
/// (bypassing RGBLA decomposition) when that array's length matches the *current* primary
/// fixture's own profile — so a passthrough captured for one family can never be replayed onto a
/// different one after a selection change (e.g. Wash's 10 bytes being handed to a Spot, which
/// would corrupt its 5-channel layout).
/// </para>
/// </summary>
public sealed class BeamEditorPassthroughTests
{
    [Theory]
    [InlineData(FixtureProfileStore.WashProfileId, 10)]
    [InlineData(FixtureProfileStore.SpotProfileId, 5)]
    [InlineData(FixtureProfileStore.SpiderProfileId, 36)]
    public void ExpectedRawChannelCount_MatchesTheFamilysChannelsLayout(string profileId, int expected)
    {
        BeamEditor.ExpectedRawChannelCount(profileId).Should().Be(expected);
    }

    [Fact]
    public void ExpectedRawChannelCount_UnknownProfile_IsNegativeOne()
    {
        // Mixed/incompatible-family selections, and any profile Channels mode does not cover,
        // must never be mistaken for a valid passthrough target.
        BeamEditor.ExpectedRawChannelCount("laser.ilda.something").Should().Be(-1);
    }

    [Theory]
    [InlineData(FixtureProfileStore.WashProfileId, 5)]   // Spot's count, not Wash's
    [InlineData(FixtureProfileStore.SpotProfileId, 10)]  // Wash's count, not Spot's
    [InlineData(FixtureProfileStore.SpiderProfileId, 10)] // Wash's count, not Spider's
    public void ExpectedRawChannelCount_RejectsAnotherFamilysByteCount(string profileId, int wrongCount)
    {
        // PushIntent's passthrough gate is `rp.Count == ExpectedRawChannelCount(primary.ProfileId)` —
        // this documents that comparison never accidentally matches a differently-sized array
        // left over from a prior, different-family selection.
        BeamEditor.ExpectedRawChannelCount(profileId).Should().NotBe(wrongCount);
    }
}
