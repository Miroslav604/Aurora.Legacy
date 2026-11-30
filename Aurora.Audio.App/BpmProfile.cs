namespace Aurora.Audio.App;

public sealed class BpmProfile
{
    public string Name   { get; init; } = string.Empty;
    public float  MinBpm { get; init; }
    public float  MaxBpm { get; init; }

    public static readonly BpmProfile SlowLounge     = new() { Name = "Slow / Lounge",    MinBpm = 60f,  MaxBpm = 100f };
    public static readonly BpmProfile DiscoFunk      = new() { Name = "Disco / Funk",     MinBpm = 90f,  MaxBpm = 130f };
    public static readonly BpmProfile ClassicPopRock = new() { Name = "Classic Pop/Rock", MinBpm = 75f,  MaxBpm = 155f };
    public static readonly BpmProfile HouseEdm       = new() { Name = "House / EDM",      MinBpm = 118f, MaxBpm = 132f };
    public static readonly BpmProfile BroadMixed     = new() { Name = "Broad Mixed",      MinBpm = 70f,  MaxBpm = 160f };

    public static readonly BpmProfile[] All =
        [SlowLounge, DiscoFunk, ClassicPopRock, HouseEdm, BroadMixed];

    public override string ToString() => $"{Name} ({MinBpm:F0}-{MaxBpm:F0} BPM)";
}
