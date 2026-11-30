namespace Aurora.Rig;

/// <summary>
/// Static in-memory catalog of all known fixture profiles. No I/O after construction.
/// </summary>
public sealed class FixtureProfileStore : IFixtureProfileStore
{
    public const string WashProfileId   = "wash.limeamber";
    public const string SpotProfileId   = "spot.rgbl.5ch";
    public const string SpiderProfileId = "spider.rgbw.36ch";
    public const string LaserProfileId  = "laser.34ch";

    /// <summary>
    /// Antari Z-350 fazer, 2-channel mode (CH1 pump, CH2 fan).
    /// See <c>Specs.Reference/Rig/02-Models.md</c>, "Default Profile Inventory".
    /// </summary>
    public const string AtmosphereProfileId = "atmosphere.fazer.2ch";

    /// <summary>
    /// Betopper LW2418 linear pixel wash, 50-channel mode (master, strobe, 8 × RGBWA+UV).
    /// See <c>Specs.Reference/Fixtures/Betopper-LW2418-Extraction.md</c>.
    /// </summary>
    public const string PixelBarProfileId = "pixelbar.rgbwauv.50ch";

    private readonly Dictionary<string, FixtureProfile> _profiles;

    public FixtureProfileStore()
    {
        _profiles = BuildProfiles().ToDictionary(p => p.ProfileId);
    }

    public FixtureProfile GetProfile(string profileId)
    {
        if (_profiles.TryGetValue(profileId, out var profile)) return profile;
        throw new InvalidOperationException($"Fixture profile '{profileId}' not registered.");
    }

    public bool TryGetProfile(string profileId, out FixtureProfile profile) =>
        _profiles.TryGetValue(profileId, out profile!);

    public IReadOnlyList<FixtureProfile> AllProfiles => [.._profiles.Values];

    private static IEnumerable<FixtureProfile> BuildProfiles()
    {
        yield return new FixtureProfile
        {
            ProfileId    = WashProfileId,
            DisplayName  = "Wash RGBLAW 10ch",
            Family       = FixtureFamily.Wash,
            ChannelCount = 10,
            Capabilities = new() { SupportsDimmer = true, SupportsStrobe = true, SupportsColor = true, SupportsUv = true },
            Channels     =
            [
                new() { Offset = 0, Label = "Master",  Role = FixtureChannelRole.MasterDimmer },
                new() { Offset = 1, Label = "Red",     Role = FixtureChannelRole.Red },
                new() { Offset = 2, Label = "Green",   Role = FixtureChannelRole.Green },
                new() { Offset = 3, Label = "Blue",    Role = FixtureChannelRole.Blue },
                new() { Offset = 4, Label = "Lime",    Role = FixtureChannelRole.Lime },
                new() { Offset = 5, Label = "Amber",   Role = FixtureChannelRole.Amber },
                new() { Offset = 6, Label = "UV",      Role = FixtureChannelRole.UV },
                new() { Offset = 7, Label = "Strobe",  Role = FixtureChannelRole.Strobe },
                new() { Offset = 8, Label = "Macro",   Role = FixtureChannelRole.Macro },
                new() { Offset = 9, Label = "Speed",   Role = FixtureChannelRole.Speed },
            ],
        };

        // ADJ Saber Spot: R=0 G=1 B=2 Lime=3 Master=4
        yield return new FixtureProfile
        {
            ProfileId    = SpotProfileId,
            DisplayName  = "Spot RGBL 5ch",
            Family       = FixtureFamily.Spot,
            ChannelCount = 5,
            Capabilities = new() { SupportsDimmer = true, SupportsStrobe = false, SupportsColor = true },
            Channels     =
            [
                new() { Offset = 0, Label = "Red",    Role = FixtureChannelRole.Red },
                new() { Offset = 1, Label = "Green",  Role = FixtureChannelRole.Green },
                new() { Offset = 2, Label = "Blue",   Role = FixtureChannelRole.Blue },
                new() { Offset = 3, Label = "Lime",   Role = FixtureChannelRole.Lime },
                new() { Offset = 4, Label = "Master", Role = FixtureChannelRole.MasterDimmer },
            ],
        };

        // Betopper LM80: CH1=TiltA CH2=TiltB CH3=Master CH4=Strobe CH5-36=8×RGBW lenses
        yield return new FixtureProfile
        {
            ProfileId    = SpiderProfileId,
            DisplayName  = "Spider RGBW 36ch",
            Family       = FixtureFamily.Spider,
            ChannelCount = 36,
            Capabilities = new() { SupportsDimmer = true, SupportsStrobe = true, SupportsColor = true,
                                   SupportsMotion = true, SupportsSegments = true },
            Channels     = BuildSpiderChannels(),
        };

        yield return new FixtureProfile
        {
            ProfileId    = LaserProfileId,
            DisplayName  = "Laser 34ch",
            Family       = FixtureFamily.Laser,
            ChannelCount = 34,
            Capabilities = new() { SupportsDimmer = false },
            Channels     = Enumerable.Range(0, 34)
                .Select(i => new FixtureChannelDefinition { Offset = i, Label = $"CH{i + 1}", Role = FixtureChannelRole.Unknown })
                .ToList(),
        };

        // Antari Z-350: CH1=Pump CH2=Fan. Both channels have a 000–004 hardware deadband and the
        // fan has no off (CH2=0 means fan 20%). MinValue/MaxValue cannot express either, so the
        // encoding lives in AtmosphereDmxMapper and nowhere else.
        yield return new FixtureProfile
        {
            ProfileId    = AtmosphereProfileId,
            DisplayName  = "Atmosphere Fazer 2ch",
            Family       = FixtureFamily.Atmosphere,
            ChannelCount = 2,
            // All six optical capabilities are false — SupportsAtmosphere is what makes that
            // deliberate rather than a misconfigured profile.
            Capabilities = new() { SupportsAtmosphere = true },
            Channels     =
            [
                new() { Offset = 0, Label = "Pump", Role = FixtureChannelRole.Pump },
                new() { Offset = 1, Label = "Fan",  Role = FixtureChannelRole.Fan },
            ],
        };

        // Betopper LW2418, 50-channel mode: CH1=Master CH2=Strobe CH3-50=8 pixels × R,G,B,W,A,UV.
        // See Specs.Reference/Fixtures/Betopper-LW2418-Extraction.md.
        yield return new FixtureProfile
        {
            ProfileId    = PixelBarProfileId,
            DisplayName  = "Pixel Bar RGBWA+UV 50ch",
            Family       = FixtureFamily.PixelBar,
            ChannelCount = 50,
            Capabilities = new() { SupportsDimmer = true, SupportsStrobe = true, SupportsColor = true,
                                   SupportsSegments = true, SupportsUv = true },
            Channels     = BuildPixelBarChannels(),
        };
    }

    private static IReadOnlyList<FixtureChannelDefinition> BuildPixelBarChannels()
    {
        var list = new List<FixtureChannelDefinition>
        {
            new() { Offset = 0, Label = "Master", Role = FixtureChannelRole.MasterDimmer },
            new() { Offset = 1, Label = "Strobe", Role = FixtureChannelRole.Strobe },
        };
        string[] colors = ["R", "G", "B", "W", "A", "UV"];
        FixtureChannelRole[] roles = [FixtureChannelRole.Red, FixtureChannelRole.Green, FixtureChannelRole.Blue,
                                      FixtureChannelRole.White, FixtureChannelRole.Amber, FixtureChannelRole.UV];
        for (int pixel = 0; pixel < 8; pixel++)
        {
            for (int ch = 0; ch < 6; ch++)
                list.Add(new()
                {
                    Offset = 2 + pixel * 6 + ch,
                    Label  = $"P{pixel + 1}.{colors[ch]}",
                    Role   = roles[ch],
                });
        }
        return list;
    }

    private static IReadOnlyList<FixtureChannelDefinition> BuildSpiderChannels()
    {
        var list = new List<FixtureChannelDefinition>
        {
            new() { Offset = 0, Label = "Tilt A",  Role = FixtureChannelRole.Tilt },
            new() { Offset = 1, Label = "Tilt B",  Role = FixtureChannelRole.Tilt },
            new() { Offset = 2, Label = "Master",  Role = FixtureChannelRole.MasterDimmer },
            new() { Offset = 3, Label = "Strobe",  Role = FixtureChannelRole.Strobe },
        };
        string[] bars   = ["A1", "A2", "A3", "A4", "B1", "B2", "B3", "B4"];
        string[] colors = ["R", "G", "B", "W"];
        FixtureChannelRole[] roles = [FixtureChannelRole.Red, FixtureChannelRole.Green,
                                      FixtureChannelRole.Blue, FixtureChannelRole.White];
        for (int lens = 0; lens < 8; lens++)
        {
            for (int ch = 0; ch < 4; ch++)
                list.Add(new()
                {
                    Offset = 4 + lens * 4 + ch,
                    Label  = $"{bars[lens]}.{colors[ch]}",
                    Role   = roles[ch],
                });
        }
        return list;
    }
}
