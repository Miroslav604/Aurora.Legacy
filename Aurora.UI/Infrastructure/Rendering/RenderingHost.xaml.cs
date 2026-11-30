using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Aurora.UI.Infrastructure.Rendering;

internal sealed partial class RenderingHost : UserControl
{
    private IRenderer?   _renderer;
    private volatile bool _needsResourceCreation;

    public RenderingHost()
    {
        InitializeComponent();
    }

    internal void SetRenderer(IRenderer renderer)
    {
        _renderer = renderer;
        _needsResourceCreation = true;
    }

    internal void PublishFrame(object frame) => _renderer?.Publish(frame);

    private void OnCreateResources(CanvasAnimatedControl sender, CanvasCreateResourcesEventArgs args)
    {
        try
        {
            _renderer?.CreateResources(sender, args);
            _needsResourceCreation = false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[RenderingHost] CreateResources: {ex.Message}");
        }
    }

    private void OnUpdate(ICanvasAnimatedControl sender, CanvasAnimatedUpdateEventArgs args)
    {
        if (sender is not CanvasAnimatedControl ctrl) return;
        try
        {
            if (_needsResourceCreation)
            {
                _renderer?.CreateResources(ctrl, new CanvasCreateResourcesEventArgs(CanvasCreateResourcesReason.FirstTime));
                _needsResourceCreation = false;
            }
            _renderer?.Update(ctrl, args);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[RenderingHost] Update: {ex.Message}");
        }
    }

    private void OnDraw(ICanvasAnimatedControl sender, CanvasAnimatedDrawEventArgs args)
    {
        if (sender is not CanvasAnimatedControl ctrl) return;
        try
        {
            _renderer?.Draw(ctrl, args);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[RenderingHost] Draw: {ex.Message}");
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        try { Surface.Paused = false; }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[RenderingHost] Loaded: {ex.Message}"); }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        try { Surface.Paused = true; }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[RenderingHost] Unloaded: {ex.Message}"); }
    }
}
