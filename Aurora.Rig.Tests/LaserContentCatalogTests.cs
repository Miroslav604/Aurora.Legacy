using System;
using System.Linq;

namespace Aurora.Rig.Tests;

/// <summary>
/// The catalog is transcribed from the fixture's documented content banks (Specs.Reference/Rig/07-Laser.md).
/// These tests guard the transcription: every named clip must be addressable and every named motion
/// level must land in the range the fixture actually reacts to.
/// </summary>
public sealed class LaserContentCatalogTests
{
    [Fact]
    public void Clips_haveDistinctNames()
        => LaserContentCatalog.Clips.Select(c => c.Name)
            .Should().OnlyHaveUniqueItems("Aurora.Show refers to clips by name");

    [Fact]
    public void Clips_haveAtLeastOneFrame()
        => LaserContentCatalog.Clips.Should().OnlyContain(c => c.FrameCount >= 1);

    [Fact]
    public void EveryClipFrame_isAddressableContent()
    {
        foreach (var clip in LaserContentCatalog.Clips)
        {
            // The movie bank holds/buffers above 234 and the geometry bank is empty above 127;
            // a clip that ran past either boundary would project nothing.
            byte lastAddressable = clip.Group >= LaserContentCatalog.GeometryGroup ? (byte)127 : (byte)234;
            int  lastFrame       = clip.FirstFrame + clip.FrameCount - 1;

            lastFrame.Should().BeLessThanOrEqualTo(lastAddressable,
                $"'{clip.Name}' must stay inside its bank");
            LaserContentCatalog.FrameSelect(clip, clip.FrameCount - 1).Should().Be((byte)lastFrame);
        }
    }

    [Fact]
    public void Clips_doNotOverlap_withinABank()
    {
        foreach (var bank in LaserContentCatalog.Clips.GroupBy(c => c.Group))
        {
            var ordered = bank.OrderBy(c => c.FirstFrame).ToList();
            for (int i = 1; i < ordered.Count; i++)
            {
                int previousEnd = ordered[i - 1].FirstFrame + ordered[i - 1].FrameCount - 1;
                ordered[i].FirstFrame.Should().BeGreaterThan((byte)previousEnd,
                    $"'{ordered[i].Name}' overlaps '{ordered[i - 1].Name}'");
            }
        }
    }

    [Fact]
    public void FrameSelect_clampsPositionsOutsideTheClip()
    {
        var dolphin = LaserContentCatalog.FindClip("Dolphin")!;

        LaserContentCatalog.FrameSelect(dolphin, -5).Should().Be(dolphin.FirstFrame);
        LaserContentCatalog.FrameSelect(dolphin, 9_999)
            .Should().Be((byte)(dolphin.FirstFrame + dolphin.FrameCount - 1));
    }

    /// <remarks>
    /// The geometry ceiling is hardware-confirmed: above 127 that bank emits nothing at all, which is why
    /// the Rig page's Shape slider takes its maximum from here instead of running to 255.
    /// </remarks>
    [Fact]
    public void LastAddressableSelect_differsPerBank()
    {
        LaserContentCatalog.LastAddressableSelect(LaserContentCatalog.GeometryGroup).Should().Be(127);
        LaserContentCatalog.LastAddressableSelect(255).Should().Be(127);
        LaserContentCatalog.LastAddressableSelect(239).Should().Be(234);
        LaserContentCatalog.LastAddressableSelect(LaserContentCatalog.MovieGroup).Should().Be(234);
    }

    [Fact]
    public void FindClip_isCaseInsensitive_andReturnsNullForUnknownNames()
    {
        LaserContentCatalog.FindClip("dolphin").Should().NotBeNull();
        LaserContentCatalog.FindClip("Kraken").Should().BeNull();
    }

    [Fact]
    public void GeometryPatterns_areDistinct_andInsideThePopulatedRange()
    {
        LaserContentCatalog.GeometryPatterns.Select(p => p.Select).Should().OnlyHaveUniqueItems();
        LaserContentCatalog.GeometryPatterns.Should().OnlyContain(p => p.Select <= 127);
    }

    [Fact]
    public void GeometryPatterns_areNamed_withNoDuplicateNames()
    {
        // The catalog's reason to exist is that callers name content and it supplies the bytes. Two
        // shapes under one name, or a blank one, puts the operator back on raw selectors — which is
        // what Specs.Reference/Rig/07-Laser.md says not to do.
        LaserContentCatalog.GeometryPatterns.Should().OnlyContain(p => !string.IsNullOrWhiteSpace(p.Name));
        LaserContentCatalog.GeometryPatterns.Select(p => p.Name).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void GeometryPatterns_stayInSelectorOrder()
    {
        // Not cosmetic. The show cycles geometry by stepping this list, and the Rig page's stepper and
        // bank B's half-catalog offset both index into it, so reordering silently changes output and
        // moves shapes out from under an operator who has learned where they sit.
        var selectors = LaserContentCatalog.GeometryPatterns.Select(p => p.Select);
        selectors.Should().BeInAscendingOrder();
    }

    [Theory]
    [InlineData(LaserMotion.Slow)]
    [InlineData(LaserMotion.Medium)]
    [InlineData(LaserMotion.Fast)]
    public void MovingMotionLevels_landInTheChannelsAutonomousRange(LaserMotion motion)
    {
        // CH6 rotates from 128 up; CH5 zoom and CH7 drift only animate from 192 up.
        LaserContentCatalog.RotationByte(motion).Should().BeGreaterThanOrEqualTo(128);
        LaserContentCatalog.ZoomByte(motion).Should().BeGreaterThanOrEqualTo(192);
        LaserContentCatalog.DriftByte(motion).Should().BeGreaterThanOrEqualTo(192);
    }

    [Fact]
    public void MotionOff_isAStaticByte_onEveryChannel()
    {
        LaserContentCatalog.RotationByte(LaserMotion.Off).Should().Be(0);
        LaserContentCatalog.ZoomByte(LaserMotion.Off).Should().Be(0);
        LaserContentCatalog.DriftByte(LaserMotion.Off).Should().Be(0);
    }

    [Fact]
    public void MotionLevels_increaseWithSpeed()
    {
        LaserContentCatalog.RotationByte(LaserMotion.Slow)
            .Should().BeLessThan(LaserContentCatalog.RotationByte(LaserMotion.Medium));
        LaserContentCatalog.RotationByte(LaserMotion.Medium)
            .Should().BeLessThan(LaserContentCatalog.RotationByte(LaserMotion.Fast));

        LaserContentCatalog.ZoomByte(LaserMotion.Slow)
            .Should().BeLessThan(LaserContentCatalog.ZoomByte(LaserMotion.Medium));
        LaserContentCatalog.DriftByte(LaserMotion.Medium)
            .Should().BeLessThan(LaserContentCatalog.DriftByte(LaserMotion.Fast));
    }

    [Fact]
    public void ColorTreatments_mapToTheirDocumentedRanges()
    {
        LaserContentCatalog.ColorByte(LaserColorTreatment.Native).Should().BeLessThanOrEqualTo(7);
        LaserContentCatalog.ColorByte(LaserColorTreatment.Cycle).Should().BeInRange(64, 95);
        LaserContentCatalog.ColorByte(LaserColorTreatment.PastelCycle).Should().BeInRange(96, 127);
    }

    [Theory]
    [InlineData(LaserColorTreatment.Red,   8,  15)]
    [InlineData(LaserColorTreatment.Lime,  16, 23)]
    [InlineData(LaserColorTreatment.Green, 24, 31)]
    [InlineData(LaserColorTreatment.Cyan,  32, 39)]
    [InlineData(LaserColorTreatment.Blue,  40, 47)]
    [InlineData(LaserColorTreatment.Pink,  48, 55)]
    [InlineData(LaserColorTreatment.White, 56, 63)]
    public void EachSolidColor_landsInItsOwnCh12Band(LaserColorTreatment color, int low, int high)
        => LaserContentCatalog.ColorByte(color).Should().BeInRange((byte)low, (byte)high);

    [Fact]
    public void SolidColors_areTheWholeGamut_andAllDistinct()
    {
        // A laser has no colours between its diode combinations. If this list ever grows, it is
        // because the fixture documentation grew — not because a caller wanted a shade.
        LaserContentCatalog.SolidColors.Should().HaveCount(7);
        LaserContentCatalog.SolidColors.Select(LaserContentCatalog.ColorByte)
            .Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void SolidColors_areNeitherNativeNorAnimated()
    {
        foreach (var color in LaserContentCatalog.SolidColors)
        {
            // Below 8 is the native palette; 64 and up animates. A solid colour must be neither.
            LaserContentCatalog.ColorByte(color).Should().BeInRange(8, 63, $"{color} is a solid colour");
        }
    }

    [Fact]
    public void EverySolidColorTreatment_isListedInSolidColors()
    {
        var animated = new[]
        {
            LaserColorTreatment.Native, LaserColorTreatment.Cycle, LaserColorTreatment.PastelCycle,
        };

        Enum.GetValues<LaserColorTreatment>().Except(animated)
            .Should().BeEquivalentTo(LaserContentCatalog.SolidColors,
                "a new solid colour must be added to SolidColors so callers can enumerate the gamut");
    }

    /// <summary>
    /// A support layer is not a look on its own, so no picker offers one — but it stays in
    /// <see cref="LaserContentCatalog.Clips"/>, because a composition has to be able to resolve it by
    /// name. Both halves matter: dropping it from <c>Clips</c> would break the pairing that needs it,
    /// and leaving it in <c>SelectableClips</c> would offer bare ground lines as a look.
    /// </summary>
    [Fact]
    public void SelectableClips_excludeSupportLayers_butClipsStillResolveThem()
    {
        var supports = LaserContentCatalog.Clips
            .Select(c => c.ComposesWith)
            .Where(name => name is not null)
            .Distinct()
            .ToList();

        supports.Should().NotBeEmpty("the ostrich/ground-lines pairing is the case this models");

        foreach (var name in supports)
        {
            LaserContentCatalog.FindClip(name!).Should().NotBeNull(
                $"'{name}' must stay resolvable for the clip that composes with it");
            LaserContentCatalog.SelectableClips.Should().NotContain(
                c => c.Name == name, $"'{name}' is a support layer, not a standalone look");
        }

        LaserContentCatalog.SelectableClips.Should().HaveCount(
            LaserContentCatalog.Clips.Count - supports.Count);
    }

    /// <summary>
    /// Every selectable clip is a real catalog clip. Guards the derivation in
    /// <c>BuildSelectableClips</c> against returning anything the rest of the system cannot look up.
    /// </summary>
    [Fact]
    public void SelectableClips_areAllRealClips()
    {
        foreach (var clip in LaserContentCatalog.SelectableClips)
            LaserContentCatalog.Clips.Should().Contain(clip);
    }

    /// <summary>
    /// The animated pool is every selectable clip that actually moves. A shuffle that lands on a still
    /// frame reads as the animation having crashed, which is the whole reason this pool exists.
    /// </summary>
    [Fact]
    public void AnimatedClips_areTheSelectableClipsThatMove()
    {
        LaserContentCatalog.AnimatedClips.Should().NotBeEmpty();

        foreach (var clip in LaserContentCatalog.AnimatedClips)
        {
            clip.FrameCount.Should().BeGreaterThan(1);
            LaserContentCatalog.SelectableClips.Should().Contain(clip);
        }

        // Stated by name as well as by rule: these are the single-frame symbols the operator asked to
        // keep out of a shuffle, and naming them here is what makes the rule's effect reviewable.
        foreach (var name in new[] { "Butterfly", "Flower", "Ground Lines" })
        {
            LaserContentCatalog.AnimatedClips.Should().NotContain(
                c => c.Name == name, $"'{name}' is a single frame, not an animation");
            LaserContentCatalog.FindClip(name).Should().NotBeNull(
                $"'{name}' is still real content a bank may name outright");
        }
    }

    /// <summary>
    /// One loop is a complete cycle under the clip's own authored playback style — the unit a shuffle
    /// counts in, so that a clip is never cut off mid-stride.
    /// </summary>
    [Theory]
    [InlineData("Dolphin",          31)]  // ForwardLoop — one pass
    [InlineData("Ostrich Run",      15)]  // ForwardLoop
    [InlineData("Pearl Dancer",     30)]  // PingPong    — (16-1)*2, the triangle wave's full period
    [InlineData("Pooh & Butterfly",  8)]  // OnceAndHold — the run to the final frame
    public void StepsPerLoop_followsTheClipsOwnPlaybackStyle(string name, int expected)
        => LaserContentCatalog.StepsPerLoop(LaserContentCatalog.FindClip(name)!).Should().Be(expected);

    /// <summary>
    /// Never zero, whatever the frame count — a zero-length loop would give a shuffle selection no
    /// duration, and the pool would stop advancing.
    /// </summary>
    [Fact]
    public void StepsPerLoop_isAlwaysAtLeastOne()
    {
        foreach (var clip in LaserContentCatalog.Clips)
            LaserContentCatalog.StepsPerLoop(clip).Should().BeGreaterThan(0);
    }

    /// <summary>
    /// Aurora.Show authors geometry by name and never by selector byte, so the by-name lookup has to
    /// agree with the by-byte one it mirrors.
    /// </summary>
    [Fact]
    public void FindGeometryPattern_byName_agreesWithTheByByteLookup()
    {
        foreach (var pattern in LaserContentCatalog.GeometryPatterns)
        {
            LaserContentCatalog.FindGeometryPattern(pattern.Name).Should().Be(pattern);
            LaserContentCatalog.FindGeometryPattern(pattern.Select).Should().Be(pattern);
        }

        LaserContentCatalog.FindGeometryPattern("spiral").Should().NotBeNull("lookup is case-insensitive");
        LaserContentCatalog.FindGeometryPattern("Not A Shape").Should().BeNull();
    }

    /// <summary>
    /// <see cref="LaserClip.ComposesWith"/> drives real output — the Rig page and the Effects editor both
    /// put the named clip on bank B unconditionally — so a name that does not resolve is a dark bank.
    /// </summary>
    [Fact]
    public void ComposesWith_namesAClipTheCatalogActuallyHas()
    {
        foreach (var clip in LaserContentCatalog.Clips)
        {
            if (clip.ComposesWith is not { } companion) continue;

            LaserContentCatalog.FindClip(companion).Should().NotBeNull(
                $"'{clip.Name}' composes with '{companion}'");
            companion.Should().NotBe(clip.Name, "a clip cannot share a fixture with itself");
        }
    }

    /// <summary>
    /// A clip drawn to be composed under another one has to hold still — ground lines that animate stop
    /// reading as ground, and two moving clips through one scanner overrun its point budget and flicker.
    /// Nothing enforces this at render time: both banks are authored independently, so this is a property
    /// of what was drawn, and the catalog is where it gets checked. It matters more now that the pairing
    /// is applied automatically rather than behind a toggle the operator might never have reached.
    /// </summary>
    [Fact]
    public void ClipsNamedAsCompanions_areStill()
    {
        var companions = LaserContentCatalog.Clips
            .Select(c => c.ComposesWith)
            .Where(name => name is not null)
            .Distinct();

        foreach (var name in companions)
            LaserContentCatalog.FindClip(name!)!.FrameCount.Should().Be(1, $"'{name}' is a support layer");
    }

    /// <summary>
    /// <c>LaserEditor</c>'s Live-mode read-back decodes a running show's rotation/zoom/drift bytes back
    /// into <see cref="LaserMotion"/> by exact match, on the strength that Aurora.Show never emits these
    /// channels any other way than through <see cref="LaserContentCatalog.RotationByte"/>/
    /// <see cref="LaserContentCatalog.ZoomByte"/>/<see cref="LaserContentCatalog.DriftByte"/> themselves.
    /// If a round trip through either forward function and its reverse ever drifted, that promise would
    /// be broken silently — the panel would just show the wrong preset lit.
    /// </summary>
    [Theory]
    [InlineData(LaserMotion.Off)]
    [InlineData(LaserMotion.Slow)]
    [InlineData(LaserMotion.Medium)]
    [InlineData(LaserMotion.Fast)]
    public void MotionByteFunctions_roundTrip(LaserMotion motion)
    {
        LaserContentCatalog.MotionFromRotationByte(LaserContentCatalog.RotationByte(motion)).Should().Be(motion);
        LaserContentCatalog.MotionFromZoomByte(LaserContentCatalog.ZoomByte(motion)).Should().Be(motion);
        LaserContentCatalog.MotionFromDriftByte(LaserContentCatalog.DriftByte(motion)).Should().Be(motion);
    }

    [Theory]
    [InlineData(LaserColorTreatment.Native)]
    [InlineData(LaserColorTreatment.Red)]
    [InlineData(LaserColorTreatment.Lime)]
    [InlineData(LaserColorTreatment.Green)]
    [InlineData(LaserColorTreatment.Cyan)]
    [InlineData(LaserColorTreatment.Blue)]
    [InlineData(LaserColorTreatment.Pink)]
    [InlineData(LaserColorTreatment.White)]
    [InlineData(LaserColorTreatment.Cycle)]
    [InlineData(LaserColorTreatment.PastelCycle)]
    public void ColorByteAndColorTreatmentFromByte_roundTrip(LaserColorTreatment treatment)
        => LaserContentCatalog.ColorTreatmentFromByte(LaserContentCatalog.ColorByte(treatment)).Should().Be(treatment);

    /// <summary>
    /// A byte this catalog did not itself produce — a <c>RawChannels</c> override, or one of CH12's
    /// unnamed bands above 127 — must read back as the "nothing special" case rather than as a guess at
    /// a named level. Picked away from every real preset byte on all four channels (144/160/192 rotation,
    /// 192/208/224 zoom, 200/216/232 drift, the color bands below) so this cannot coincide with one.
    /// </summary>
    [Fact]
    public void UnrecognisedBytes_decodeToTheNeutralCase_notToAGuess()
    {
        const byte unrecognised = 100;

        LaserContentCatalog.MotionFromRotationByte(unrecognised).Should().Be(LaserMotion.Off);
        LaserContentCatalog.MotionFromZoomByte(unrecognised).Should().Be(LaserMotion.Off);
        LaserContentCatalog.MotionFromDriftByte(unrecognised).Should().Be(LaserMotion.Off);
        LaserContentCatalog.ColorTreatmentFromByte(unrecognised).Should().Be(LaserColorTreatment.Native);
    }
}
