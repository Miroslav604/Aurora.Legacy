using Microsoft.UI.Xaml;
using System.Threading;
using Aurora.Audio;
using Aurora.Dmx;
using Aurora.Rig;
using Aurora.Show;
using Aurora.UI.Shell;
using Aurora.UI.Services;

namespace Aurora.UI;

public sealed partial class App : Application
{
    private AuroraWindow? _window;
    private int           _shutdownStarted;

    private IAudioService?         _audioService;
    private IDmxService?           _dmxService;
    private AuroraSessionService?  _sessionService;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            System.Diagnostics.Debug.WriteLine($"[Aurora] Unhandled exception: {e.Exception}");
            e.Handled = false;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // 1. Validate rig before starting anything
        var profileStore = new FixtureProfileStore();
        var rig          = RigDefinition.CreateDefaultRig();
        var validation   = new RigValidator().Validate(rig, profileStore);
        if (!validation.IsValid)
        {
            // Throw rather than exit. The rig is authored in code, so an invalid rig is a
            // programming error with nothing to recover from at runtime — the same case
            // VibeCatalog and FixtureProfileStore already handle by throwing. Exiting would
            // discard the cause and leave only a Debug.WriteLine to find in the Output window;
            // the exception carries the reason and a stack trace, and the UnhandledException
            // handler above already declines to swallow it.
            //
            // Every error is listed, not just the first, so a rig with three mistakes takes one
            // run to diagnose rather than three.
            var errors = validation.Errors.Select(e => e.FixtureId is { } id
                ? $"  - (fixture {id}) {e.Message}"
                : $"  - {e.Message}");

            throw new InvalidOperationException(
                $"Rig validation failed:{Environment.NewLine}" +
                string.Join(Environment.NewLine, errors));
        }

        // 2. Create services
        var audioService   = new AudioService();
        var showService    = ShowService.Create(rig);
        var rigService     = RigService.CreateDefault();
        var sessionService = new AuroraSessionService(audioService, showService, rigService);
        var dmxService     = DmxService.Create(rig, sessionService.GetFrameDelegate());

        _audioService   = audioService;
        _dmxService     = dmxService;
        _sessionService = sessionService;

        // 3. UI-facing adapters
        var audioSampler = new AudioUiSampler(audioService);

        // 4. Window
        _window = new AuroraWindow(audioSampler, dmxService, rig, sessionService);
        _window.Closed += OnWindowClosed;
        _window.Activate();

        // 5. Start services
        _ = StartServicesAsync(audioService, sessionService, dmxService);
    }

    private async Task StartServicesAsync(
        IAudioService audio,
        AuroraSessionService session,
        IDmxService dmx)
    {
        try
        {
            // Each step checks the shutdown guard first. Today every StartAsync completes
            // synchronously so this never yields, but if one ever does, a close landing mid-startup
            // must not start a service the cleanup below has already torn down.
            if (Volatile.Read(ref _shutdownStarted) != 0) return;
            await audio.StartAsync();

            if (Volatile.Read(ref _shutdownStarted) != 0) return;
            session.Start();

            if (Volatile.Read(ref _shutdownStarted) != 0) return;
            await dmx.StartAsync();
        }
        catch (Exception ex)
        {
            // A startup failure — no audio endpoint, for instance — used to sit unobserved in a
            // Task field and resurface as an UnobservedTaskException during finalisation, long
            // after the fact and usually while closing. Report it where it happens.
            System.Diagnostics.Debug.WriteLine($"[Aurora] Service startup failed: {ex}");
        }
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        if (Interlocked.Exchange(ref _shutdownStarted, 1) != 0)
            return;

        // Defer the actual window close until cleanup below finishes. Without this, the
        // window/message loop tears down as soon as this handler returns, racing the
        // native COM apartment teardown against whatever cleanup is still in flight —
        // observed as an unhandled COMException (and, with async cleanup that resumes off
        // the UI thread, a native access violation) on shutdown.
        //
        // Cleanup is done synchronously (blocking this UI-thread call) rather than with
        // async/await specifically so we never leave the UI thread — DmxService/AudioService
        // teardown runs entirely on background tasks and doesn't need the UI thread, so this
        // cannot deadlock, and it removes any ambiguity about which thread resumes after an
        // await. Window.Close() below is then guaranteed to run on the UI thread that
        // originally owns it.
        args.Handled = true;

        _sessionService?.Stop();

        if (_dmxService is not null)
            _dmxService.DisposeAsync().AsTask().GetAwaiter().GetResult();

        if (_audioService is not null)
        {
            // Stop before dispose, unconditionally. Testing `is IDisposable` first made the
            // StopAsync branch dead code for the concrete AudioService, so capture was never
            // actually stopped — only the device dropped.
            _audioService.StopAsync().GetAwaiter().GetResult();
            (_audioService as IDisposable)?.Dispose();
        }

        // Close on a fresh dispatch rather than from inside this handler. A re-entrant Close()
        // issued while Closed is still being dispatched does not take effect, so the cancel above
        // was the only thing that happened on the first click and the window stayed open — the
        // window then needed a second click, which short-circuits on the guard above and closes.
        // Enqueueing runs Close() after this dispatch unwinds, still on the UI thread that owns
        // the window, so the ea0bd7d thread-affinity fix is preserved.
        _window?.DispatcherQueue.TryEnqueue(() => _window?.Close());
    }
}
