using System.Text;
using Aurora.Audio;

namespace Aurora.Audio.App;

internal sealed class Dashboard
{
    private readonly IAudioService  _service;
    private ReferenceSong? _refSong;

    // ── event counters ──────────────────────────────────────────────────────
    private long _beats, _bars, _bpmChanges;

    // ── flash timestamps ────────────────────────────────────────────────────
    private DateTimeOffset _lastBeat       = DateTimeOffset.MinValue;
    private DateTimeOffset _lastTransient  = DateTimeOffset.MinValue;
    private DateTimeOffset _lastEnergyRise = DateTimeOffset.MinValue;
    private DateTimeOffset _lastBarBound   = DateTimeOffset.MinValue;

    // ── sparklines ──────────────────────────────────────────────────────────
    private const int SparkLen = 48;
    private readonly float[] _bpmSpark    = new float[SparkLen];
    private readonly float[] _energySpark = new float[SparkLen];
    private int _sparkHead;

    // ── view ────────────────────────────────────────────────────────────────
    private bool _frozen;
    private bool _selectingSong;
    private const int RefreshMs = 100;

    public Dashboard(IAudioService service, ReferenceSong? refSong = null)
    {
        _service = service;
        _refSong = refSong;

        service.Events.Subscribe<BeatEvent>(e =>
        {
            Interlocked.Increment(ref _beats);
            _lastBeat = e.CapturedAt;
            if (e.IsBarBoundary) { Interlocked.Increment(ref _bars); _lastBarBound = e.CapturedAt; }
        });
        service.Events.Subscribe<BpmChangedEvent>(_ => Interlocked.Increment(ref _bpmChanges));
    }

    public async Task RunAsync(CancellationToken ct)
    {
        Console.CursorVisible = false;
        Console.Clear();

        var keyTask = Task.Run(() => HandleKeys(ct), ct);

        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(RefreshMs));
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (!_frozen && !_selectingSong)
                {
                    UpdateSparksAndFlashes();
                    Render();
                }
            }
        }
        catch (OperationCanceledException) { }

        try { await keyTask; } catch { }

        Console.CursorVisible = true;
        Console.Clear();
        var st = _service.Status;
        Console.WriteLine("Aurora.Audio Monitor stopped.");
        Console.WriteLine($"Dropped events: {st.DroppedEventCount}");
    }

    // ── keyboard ─────────────────────────────────────────────────────────────

    private void HandleKeys(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (!Console.KeyAvailable) { Thread.Sleep(50); continue; }
            switch (Console.ReadKey(intercept: true).Key)
            {
                case ConsoleKey.F: _frozen = !_frozen; break;
                case ConsoleKey.C: ResetCounters();    break;
                case ConsoleKey.L: Console.Clear();    break;
                case ConsoleKey.S: DoSongSelection();  break;
            }
        }
    }

    private void DoSongSelection()
    {
        _selectingSong = true;
        Console.CursorVisible = true;
        Console.Clear();
        _refSong = SongSelector.Run();
        Console.CursorVisible = false;
        Console.Clear();
        _selectingSong = false;
    }

    // ── spark + flash update ──────────────────────────────────────────────────

    private void UpdateSparksAndFlashes()
    {
        var snap = _service.Latest;
        if (snap == null) return;

        int i = _sparkHead % SparkLen;
        _bpmSpark[i]    = snap.Rhythm.Bpm.Bpm;
        _energySpark[i] = snap.Energy.Overall;
        _sparkHead++;

        if (snap.Energy.Transient.IsHit)
            _lastTransient = snap.CapturedAt;

        if (snap.Energy.EnergyDelta > 0.08f)
            _lastEnergyRise = snap.CapturedAt;
    }

    // ── render ────────────────────────────────────────────────────────────────

    private void Render()
    {
        var snap   = _service.Latest;
        var status = _service.Status;
        var now    = DateTimeOffset.UtcNow;

        Console.SetCursorPosition(0, 0);

        RenderHeader(status, snap);

        if (snap == null)
        {
            Ln("  Waiting for audio...");
            Ln();
            RenderHelp();
            return;
        }

        RenderLevel(snap);
        RenderRhythm(snap, now);
        RenderEnergy(snap, now);
        RenderHelp();
    }

    // ── header ────────────────────────────────────────────────────────────────

    private static void RenderHeader(AudioStatus status, AudioSnapshot? snap)
    {
        string conn  = status.IsConnected ? Fg("* LIVE", Green) : Fg("- --  ", DarkGray);
        string dev   = Trunc(status.DeviceName ?? "no device", 42);
        string frame = snap != null ? $"fr:{snap.FrameId,6}" : "        ";
        string drop  = status.DroppedEventCount > 0 ? Fg($"  drop:{status.DroppedEventCount}", Red) : "";
        Ln($"+- Aurora.Audio Monitor  {conn}  {dev,-42}  {frame}{drop}");
        Sep();
    }

    // ── level ─────────────────────────────────────────────────────────────────

    private static void RenderLevel(AudioSnapshot snap)
    {
        var l = snap.Level;
        float rmsNorm = Math.Clamp((l.RmsDb + 60f) / 60f, 0f, 1f);
        string meter  = LevelBar(rmsNorm, 36, l.IsClipping);

        string tags = "";
        if (l.IsClipping)                          tags += Fg(" [CLIP]", Red);
        if (snap.Quiet.IsSilent)                   tags += Fg(" silent", DarkGray);
        else if (snap.Quiet.IsQuiet)               tags += Fg($" quiet {snap.Quiet.Duration:F0}s", DarkYellow);
        if ((snap.Flags & FrameFlags.Warmup) != 0) tags += Fg(" warmup", DarkCyan);

        Ln($"  LEVEL   {meter} {l.RmsDb,6:F1} dB  Peak:{l.PeakDb,5:F1} dB  Q:{snap.Quality.SignalQuality:F2}{tags}");
        Sep();
    }

    // ── rhythm ────────────────────────────────────────────────────────────────

    private void RenderRhythm(AudioSnapshot snap, DateTimeOffset now)
    {
        var r = snap.Rhythm;
        var b = r.Beat;
        bool beatFlash = (now - _lastBeat).TotalMilliseconds     < 120;
        bool barFlash  = (now - _lastBarBound).TotalMilliseconds < 200;

        var relColor = r.Reliability switch
        {
            RhythmReliability.Stable        => Green,
            RhythmReliability.Approximate   => Yellow,
            RhythmReliability.TransientOnly => DarkYellow,
            _                               => DarkGray,
        };

        string bpmStr = r.Bpm.Bpm > 0 ? $"{r.Bpm.Bpm,6:F1}" : "  --.-";
        float  intMs  = r.Bpm.Bpm > 0 ? 60000f / r.Bpm.Bpm : 0f;
        string intStr = r.Bpm.Bpm > 0 ? $"{intMs:F0} ms" : "--";

        string phaseBar = PhaseBar(b.Phase, 40, beatFlash);
        string beatMark = beatFlash ? Fg(" [BEAT]", Magenta) : $"  {b.BeatInBar}/4  ";
        string barMark  = barFlash  ? Fg(" [BAR]",  Yellow)  : "       ";

        string spark = BpmSparkline();

        Ln($"  RHYTHM  BPM: {Fg(bpmStr, Cyan)}  conf:{r.Bpm.Confidence:F2}  stab:{r.Bpm.Stability:F2}  {Fg(r.Reliability.ToString(), relColor),-24}  interval:{intStr}");
        Ln($"          Phase {phaseBar}{beatMark}{barMark}  beats:{Interlocked.Read(ref _beats),5}  bars:{Interlocked.Read(ref _bars),3}  BPM~:{_bpmChanges,3}");
        Ln($"          BPM [60-180]  {spark}");
        RenderDetectors(r);
        RenderRefSong(r.Bpm.Bpm);
        Sep();
    }

    private static void RenderDetectors(RhythmState r)
    {
        static string Det(string name, RhythmDetectorState d)
        {
            if (!d.IsActive)
                return Fg($"{name}:  --.-  c:----", DarkGray);
            var col = d.Confidence >= 0.40f ? Green : Yellow;
            return $"{name}:{Fg($"{d.Bpm,6:F1}", col)}  c:{Fg($"{d.Confidence:F2}", col)}";
        }

        Ln($"          {Det("A", r.DetectorA)}   {Det("B", r.DetectorB)}   {Det("C", r.DetectorC)}");
    }

    private void RenderRefSong(float detectedBpm)
    {
        if (_refSong == null) return;

        float diff     = detectedBpm > 0 ? detectedBpm - _refSong.ExpectedBpm : float.NaN;
        string diffStr = float.IsNaN(diff) ? "--" : $"{diff:+0.0;-0.0}";
        var diffColor  = Math.Abs(diff) <= 2f ? Green : Math.Abs(diff) <= 5f ? Yellow : Red;
        string refBpm  = $"{_refSong.ExpectedBpm:F0}";
        string title   = Trunc($"\"{_refSong.Title}\" - {_refSong.Artist}", 44);

        Ln($"          Ref: {title,-46}  exp:{refBpm,3} BPM  diff:{Fg(diffStr, float.IsNaN(diff) ? DarkGray : diffColor)}");
    }

    // bar widths — all three rows use these constants so they stay in sync
    private const string BarEmpty   = "[........................................]";
    private const string BarHalf    = "[####################...................]";
    private const string BarFull    = "[########################################]";

    private void RenderTriggers(AudioSnapshot snap, bool beatFlash, bool barFlash, bool transFlash, bool riseFlash)
    {
        bool suppressed = snap.Quiet.IsSilent || (snap.Quiet.IsQuiet && snap.Quiet.Duration >= 0.5f);
        string suppressReason = snap.Quiet.IsSilent ? "silent" : $"quiet {snap.Quiet.Duration:F0}s";

        string beatBar, beatLabel, beatColor;
        string nrgBar,  nrgLabel,  nrgColor;
        string selBar,  selLabel,  selColor;

        // ── BEAT row ──────────────────────────────────────────────────────────
        if (suppressed)
        {
            beatBar = BarEmpty; beatLabel = "suppressed: " + suppressReason; beatColor = nameof(DarkGray);
        }
        else if (snap.Rhythm.Reliability == RhythmReliability.Stable)
        {
            if      (barFlash)  { beatBar = BarFull;  beatLabel = "BAR BOUNDARY"; beatColor = nameof(Green); }
            else if (beatFlash) { beatBar = BarHalf;  beatLabel = "beat";          beatColor = nameof(Green); }
            else                { beatBar = BarEmpty; beatLabel = $"locked {snap.Rhythm.Bpm.Bpm:F1} BPM"; beatColor = nameof(Green); }
        }
        else
        {
            beatBar = BarEmpty; beatLabel = snap.Rhythm.Reliability.ToString().ToLowerInvariant(); beatColor = nameof(DarkGray);
        }

        // ── ENERGY row ────────────────────────────────────────────────────────
        if (suppressed)
        {
            nrgBar = BarEmpty; nrgLabel = "suppressed: " + suppressReason; nrgColor = nameof(DarkGray);
        }
        else if (transFlash) { nrgBar = BarFull; nrgLabel = "transient hit"; nrgColor = nameof(Yellow); }
        else if (riseFlash)  { nrgBar = BarHalf; nrgLabel = "energy rise";   nrgColor = nameof(Yellow); }
        else
        {
            bool weak = snap.Energy.Section is MusicEnergyState.Silent or MusicEnergyState.LowEnergy or MusicEnergyState.Unknown;
            nrgBar = BarEmpty; nrgLabel = weak ? "low energy" : snap.Energy.Section.ToString().ToLowerInvariant(); nrgColor = weak ? nameof(DarkGray) : nameof(Yellow);
        }

        // ── SELECTED row ──────────────────────────────────────────────────────
        if (suppressed)
        {
            selBar = BarEmpty; selLabel = ">> suppressed"; selColor = nameof(DarkGray);
        }
        else if (snap.Rhythm.Reliability == RhythmReliability.Stable)
        {
            if      (barFlash)  { selBar = BarFull;  selLabel = ">> BAR BOUNDARY";   selColor = nameof(Green); }
            else if (beatFlash) { selBar = BarHalf;  selLabel = ">> beat";            selColor = nameof(Green); }
            else                { selBar = BarEmpty; selLabel = $">> beat sync, {snap.Rhythm.Bpm.Bpm:F1} BPM"; selColor = nameof(Green); }
        }
        else if (transFlash) { selBar = BarFull; selLabel = ">> transient";    selColor = nameof(Yellow); }
        else if (riseFlash)  { selBar = BarHalf; selLabel = ">> energy rise";  selColor = nameof(Yellow); }
        else if (snap.Rhythm.Reliability is RhythmReliability.Approximate or RhythmReliability.TransientOnly)
        {
            bool weak = snap.Energy.Section is MusicEnergyState.Silent or MusicEnergyState.LowEnergy or MusicEnergyState.Unknown;
            selBar = BarEmpty; selLabel = weak ? ">> timer fallback" : ">> energy sync"; selColor = weak ? nameof(DarkGray) : nameof(Yellow);
        }
        else
        {
            selBar = BarEmpty; selLabel = ">> timer fallback"; selColor = nameof(DarkGray);
        }

        ConsoleColor BeatC = beatColor == nameof(Green) ? Green : DarkGray;
        ConsoleColor NrgC  = nrgColor  == nameof(Yellow) ? Yellow : DarkGray;
        ConsoleColor SelC  = selColor  == nameof(Green) ? Green : selColor == nameof(Yellow) ? Yellow : DarkGray;

        Ln($"  BEAT     {Fg(beatBar, BeatC)}  {beatLabel}");
        Ln($"  ENERGY   {Fg(nrgBar,  NrgC)}  {nrgLabel}");
        Ln($"  SELECTED {Fg(selBar,  SelC)}  {selLabel}");
    }

    // ── energy ────────────────────────────────────────────────────────────────

    private void RenderEnergy(AudioSnapshot snap, DateTimeOffset now)
    {
        var e           = snap.Energy;
        bool beatFlash  = (now - _lastBeat).TotalMilliseconds       < 120;
        bool barFlash   = (now - _lastBarBound).TotalMilliseconds   < 200;
        bool transFlash = (now - _lastTransient).TotalMilliseconds  < 150;
        bool riseFlash  = (now - _lastEnergyRise).TotalMilliseconds < 300;

        var secColor = e.Section switch
        {
            MusicEnergyState.Groove    => Green,
            MusicEnergyState.LowEnergy => DarkGray,
            MusicEnergyState.Silent    => DarkGray,
            _                          => Gray,
        };

        string deltaArrow = e.EnergyDelta > 0.05f  ? Fg("^", Yellow)
                          : e.EnergyDelta < -0.05f ? Fg("v", DarkCyan)
                          : "-";
        string deltaStr = $"{e.EnergyDelta:+0.00;-0.00}";
        string transStr = transFlash
            ? Fg("[TRANSIENT]", Cyan)
            : $"transient:{e.Transient.Strength:F2}";

        string spark = EnergySparkline();

        Ln($"  ENERGY  {Fg($"{e.Section,-12}", secColor)}  conf:{e.SectionConfidence:F2}  d:{deltaArrow}{deltaStr}  overall:{e.Overall:F3}  {transStr}");
        Ln($"          NRG [0-1]     {spark}");
        Sep();
        RenderTriggers(snap, beatFlash, barFlash, transFlash, riseFlash);
        Sep();
    }


    // ── help ──────────────────────────────────────────────────────────────────

    private static void RenderHelp()
    {
        Ln("  F: freeze   C: reset counters   L: redraw   S: song select   Ctrl+C: quit");
    }

    // ── sparklines ────────────────────────────────────────────────────────────

    private string BpmSparkline()
    {
        // ASCII ramp: space = no data, then low-to-high
        const string chars = " ._-=+#@";
        float min = 60f, max = 180f;
        var sb = new StringBuilder(SparkLen);
        for (int i = 0; i < SparkLen; i++)
        {
            float v = _bpmSpark[(_sparkHead - SparkLen + i + SparkLen * 2) % SparkLen];
            if (v <= 0) { sb.Append(' '); continue; }
            int idx = 1 + (int)Math.Clamp((v - min) / (max - min) * (chars.Length - 2), 0, chars.Length - 2);
            sb.Append(chars[idx]);
        }
        return sb.ToString();
    }

    private string EnergySparkline()
    {
        const string chars = " ._-=+#@";
        var sb = new StringBuilder(SparkLen);
        for (int i = 0; i < SparkLen; i++)
        {
            float v = _energySpark[(_sparkHead - SparkLen + i + SparkLen * 2) % SparkLen];
            int idx = (int)Math.Clamp(v * (chars.Length - 1) * 4f, 0, chars.Length - 1);
            sb.Append(chars[idx]);
        }
        return sb.ToString();
    }

    // ── drawing primitives ────────────────────────────────────────────────────

    private static string PhaseBar(float phase, int width, bool flash)
    {
        int pos = Math.Clamp((int)(phase * width), 0, width - 1);
        var sb  = new StringBuilder(width + 2);
        sb.Append('[');
        for (int i = 0; i < width; i++)
        {
            if (i == pos) sb.Append(flash ? Fg("#", Magenta) : Fg("|", Cyan));
            else          sb.Append('.');
        }
        sb.Append(']');
        return sb.ToString();
    }

    private static string LevelBar(float norm, int width, bool clipping)
    {
        int filled = Math.Clamp((int)(norm * width), 0, width);
        var color  = clipping ? Red : norm > 0.85f ? Yellow : Green;
        return "[" + Fg(new string('#', filled), color) + new string('.', width - filled) + "]";
    }

    private static void Sep() => Ln("  " + new string('-', 76));

    private static void Ln(string s = "")
    {
        int w = Console.WindowWidth;
        if (w <= 0) w = 120;
        Console.WriteLine(s.Length < w ? s.PadRight(w - 1) : s);
    }

    private static string Trunc(string s, int max)
        => s.Length <= max ? s : s[..(max - 1)] + "~";

    // ── ANSI colour ───────────────────────────────────────────────────────────

    private const ConsoleColor Green      = ConsoleColor.Green;
    private const ConsoleColor Yellow     = ConsoleColor.Yellow;
    private const ConsoleColor DarkYellow = ConsoleColor.DarkYellow;
    private const ConsoleColor DarkGray   = ConsoleColor.DarkGray;
    private const ConsoleColor DarkCyan   = ConsoleColor.DarkCyan;
    private const ConsoleColor Red        = ConsoleColor.Red;
    private const ConsoleColor Magenta    = ConsoleColor.Magenta;
    private const ConsoleColor Cyan       = ConsoleColor.Cyan;
    private const ConsoleColor Blue       = ConsoleColor.Blue;
    private const ConsoleColor Gray       = ConsoleColor.Gray;

    private static string Fg(string text, ConsoleColor color)
    {
        int code = color switch
        {
            ConsoleColor.Black       => 30, ConsoleColor.DarkRed     => 31,
            ConsoleColor.DarkGreen   => 32, ConsoleColor.DarkYellow  => 33,
            ConsoleColor.DarkBlue    => 34, ConsoleColor.DarkMagenta => 35,
            ConsoleColor.DarkCyan    => 36, ConsoleColor.Gray        => 37,
            ConsoleColor.DarkGray    => 90, ConsoleColor.Red         => 91,
            ConsoleColor.Green       => 92, ConsoleColor.Yellow      => 93,
            ConsoleColor.Blue        => 94, ConsoleColor.Magenta     => 95,
            ConsoleColor.Cyan        => 96, ConsoleColor.White       => 97,
            _ => 37,
        };
        return $"\x1b[{code}m{text}\x1b[0m";
    }

    // ── counters ──────────────────────────────────────────────────────────────

    private void ResetCounters()
    {
        Interlocked.Exchange(ref _beats,      0);
        Interlocked.Exchange(ref _bars,       0);
        Interlocked.Exchange(ref _bpmChanges, 0);
    }
}
