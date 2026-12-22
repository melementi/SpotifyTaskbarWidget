using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SpotifyTaskbarWidget.Preview;

// Usage: SpotifyTaskbarWidget.Preview <output folder>    draws the contact sheets at the display's scale
//        SpotifyTaskbarWidget.Preview --clicks           checks what clicks do; the exit code is the number of failures
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                app.Shutdown(args is ["--clicks"] ? await ClickChecks.RunAsync() : await Sheets.DrawAsync(args[0]));
            }
            catch (Exception exception)
            {
                Console.WriteLine(exception);
                app.Shutdown(1);
            }
        }, DispatcherPriority.ApplicationIdle);
        return app.Run();
    }
}
