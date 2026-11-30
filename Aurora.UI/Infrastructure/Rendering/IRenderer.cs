using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;

namespace Aurora.UI.Infrastructure.Rendering;

internal interface IRenderer
{
    void CreateResources(CanvasAnimatedControl sender, CanvasCreateResourcesEventArgs args);
    void Update(CanvasAnimatedControl sender, CanvasAnimatedUpdateEventArgs args);
    void Draw(CanvasAnimatedControl sender, CanvasAnimatedDrawEventArgs args);
    void Publish(object frame);
    void Unload();
}
