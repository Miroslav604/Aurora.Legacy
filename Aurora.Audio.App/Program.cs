using System.Text;
using Aurora.Audio;
using Aurora.Audio.App;

Console.OutputEncoding = Encoding.UTF8;
Console.Title = "Aurora.Audio Monitor";

var song    = SongSelector.Run();
var service = new AudioService();
var cts     = new CancellationTokenSource();

Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

await service.StartAsync();

var dashboard = new Dashboard(service, song);

try
{
    await dashboard.RunAsync(cts.Token);
}
finally
{
    await service.StopAsync();
}
