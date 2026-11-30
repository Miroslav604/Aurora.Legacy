namespace Aurora.Audio.App;

/// <summary>
/// Reference song with expected audio analysis values for testing and calibration.
/// </summary>
public sealed class ReferenceSong
{
    public string Title { get; init; } = string.Empty;
    public string Artist { get; init; } = string.Empty;
    public float ExpectedBpm { get; init; }
    public string ExpectedSection { get; init; } = string.Empty;
    public string Notes { get; init; } = string.Empty;

    /// <summary>
    /// Reference songs for Slow/Lounge profile (60-100 BPM).
    /// </summary>
    public static readonly ReferenceSong[] SlowLoungeSongs =
    [
        new()
        {
            Title = "Teardrop",
            Artist = "Massive Attack",
            ExpectedBpm = 73f,
            ExpectedSection = "Low Energy / Breakdown",
            Notes = "Trip-hop with sparse beats, ethereal vocals"
        },
        new()
        {
            Title = "Glory Box",
            Artist = "Portishead",
            ExpectedBpm = 76f,
            ExpectedSection = "Low Energy",
            Notes = "Downtempo with prominent kick and snare"
        },
        new()
        {
            Title = "Someone Like You",
            Artist = "Adele",
            ExpectedBpm = 67f,
            ExpectedSection = "Low Energy / Breakdown",
            Notes = "Piano ballad, minimal percussion in verses"
        }
    ];

    /// <summary>
    /// Reference songs for Disco/Funk profile (90-130 BPM).
    /// </summary>
    public static readonly ReferenceSong[] DiscoFunkSongs =
    [
        new()
        {
            Title = "Le Freak",
            Artist = "Chic",
            ExpectedBpm = 120f,
            ExpectedSection = "Build / Climax",
            Notes = "Classic disco with steady four-on-the-floor"
        },
        new()
        {
            Title = "Superstition",
            Artist = "Stevie Wonder",
            ExpectedBpm = 101f,
            ExpectedSection = "Climax",
            Notes = "Funk with prominent hi-hat and clavinet"
        },
        new()
        {
            Title = "Get Lucky",
            Artist = "Daft Punk ft. Pharrell Williams",
            ExpectedBpm = 116f,
            ExpectedSection = "Build / Climax",
            Notes = "Nu-disco with consistent groove"
        }
    ];

    /// <summary>
    /// Reference songs for Classic Pop/Rock profile (75-155 BPM).
    /// </summary>
    public static readonly ReferenceSong[] ClassicPopRockSongs =
    [
        new()
        {
            Title = "Billie Jean",
            Artist = "Michael Jackson",
            ExpectedBpm = 117f,
            ExpectedSection = "Build / Climax",
            Notes = "Pop with iconic drum pattern and bassline"
        },
        new()
        {
            Title = "Seven Nation Army",
            Artist = "The White Stripes",
            ExpectedBpm = 124f,
            ExpectedSection = "Climax",
            Notes = "Rock with distinctive bass riff, heavy drums"
        },
        new()
        {
            Title = "Sweet Child O' Mine",
            Artist = "Guns N' Roses",
            ExpectedBpm = 125f,
            ExpectedSection = "Build / Climax",
            Notes = "Rock ballad with strong drum presence"
        },
        new()
        {
            Title = "Blinding Lights",
            Artist = "The Weeknd",
            ExpectedBpm = 171f,
            ExpectedSection = "Build / Climax",
            Notes = "Synthwave pop, double-time feel (86 BPM half-time)"
        }
    ];

    /// <summary>
    /// Reference songs for House/EDM profile (118-132 BPM).
    /// </summary>
    public static readonly ReferenceSong[] HouseEdmSongs =
    [
        new()
        {
            Title = "One More Time",
            Artist = "Daft Punk",
            ExpectedBpm = 123f,
            ExpectedSection = "Climax",
            Notes = "French house with consistent four-on-the-floor"
        },
        new()
        {
            Title = "Levels",
            Artist = "Avicii",
            ExpectedBpm = 126f,
            ExpectedSection = "Build / Climax",
            Notes = "Progressive house with clear build/drop structure"
        },
        new()
        {
            Title = "Don't You Worry Child",
            Artist = "Swedish House Mafia",
            ExpectedBpm = 128f,
            ExpectedSection = "Build / Climax",
            Notes = "Progressive house with energetic drops"
        }
    ];

    /// <summary>
    /// Reference songs for Broad Mixed profile (70-160 BPM).
    /// </summary>
    public static readonly ReferenceSong[] BroadMixedSongs =
    [
        new()
        {
            Title = "Uptown Funk",
            Artist = "Mark Ronson ft. Bruno Mars",
            ExpectedBpm = 115f,
            ExpectedSection = "Climax",
            Notes = "Funk-pop with strong percussion across range"
        },
        new()
        {
            Title = "Shape of You",
            Artist = "Ed Sheeran",
            ExpectedBpm = 96f,
            ExpectedSection = "Build / Climax",
            Notes = "Pop with dancehall influence, steady beat"
        },
        new()
        {
            Title = "Radioactive",
            Artist = "Imagine Dragons",
            ExpectedBpm = 136f,
            ExpectedSection = "Build / Climax",
            Notes = "Alternative rock with electronic elements"
        }
    ];

    /// <summary>
    /// Gets reference songs for a given BPM profile.
    /// </summary>
    public static ReferenceSong[] GetSongsForProfile(BpmProfile profile)
    {
        if (profile == BpmProfile.SlowLounge)
            return SlowLoungeSongs;
        if (profile == BpmProfile.DiscoFunk)
            return DiscoFunkSongs;
        if (profile == BpmProfile.ClassicPopRock)
            return ClassicPopRockSongs;
        if (profile == BpmProfile.HouseEdm)
            return HouseEdmSongs;
        if (profile == BpmProfile.BroadMixed)
            return BroadMixedSongs;

        return [];
    }

    public override string ToString()
    {
        return $"\"{Title}\" by {Artist} ({ExpectedBpm:F0} BPM)";
    }
}
