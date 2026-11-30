namespace Aurora.Audio.App;

internal static class SongSelector
{
    public static ReferenceSong? Run()
    {
        Console.Clear();
        Console.WriteLine("Aurora.Audio Monitor — Song Selection");
        Console.WriteLine(new string('=', 50));
        Console.WriteLine();
        Console.WriteLine("Select a BPM profile (or Enter to skip):");
        Console.WriteLine();

        for (int i = 0; i < BpmProfile.All.Length; i++)
            Console.WriteLine($"  {i + 1}. {BpmProfile.All[i]}");

        Console.WriteLine();
        Console.Write("Profile [1-5]: ");

        var line = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(line) || !int.TryParse(line, out int profileIdx) || profileIdx < 1 || profileIdx > BpmProfile.All.Length)
        {
            Console.WriteLine("Skipping song selection.");
            Thread.Sleep(600);
            return null;
        }

        var profile = BpmProfile.All[profileIdx - 1];
        var songs   = ReferenceSong.GetSongsForProfile(profile);

        Console.WriteLine();
        Console.WriteLine($"Songs in '{profile.Name}':");
        Console.WriteLine();

        for (int i = 0; i < songs.Length; i++)
        {
            var s = songs[i];
            Console.WriteLine($"  {i + 1}. \"{s.Title}\" — {s.Artist}");
            Console.WriteLine($"       {s.ExpectedBpm:F0} BPM  |  {s.Notes}");
            Console.WriteLine();
        }

        Console.Write($"Song [1-{songs.Length}]: ");
        line = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(line) || !int.TryParse(line, out int songIdx) || songIdx < 1 || songIdx > songs.Length)
        {
            Console.WriteLine("Skipping song selection.");
            Thread.Sleep(600);
            return null;
        }

        var selected = songs[songIdx - 1];
        Console.WriteLine();
        Console.WriteLine($"Selected: {selected}");
        Thread.Sleep(800);
        return selected;
    }
}
