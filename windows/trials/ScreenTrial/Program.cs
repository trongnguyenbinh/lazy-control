using System.Windows;

namespace ScreenTrial;

internal static class Program
{
    [STAThread]
    private static int Main(string[] arguments)
    {
        var options = Options.Parse(arguments);
        if (options is null)
        {
            Console.Error.WriteLine(Options.Usage);
            return 2;
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (options.Command == "pattern")
        {
            app.Startup += (_, _) => new PatternWindow(options).Open();
            _ = Task.Run(() =>
            {
                while (Console.In.ReadLine() is not null)
                {
                }
                Environment.Exit(0);
            });
            return app.Run();
        }
        var result = 1;
        app.Startup += async (_, _) =>
        {
            try
            {
                using var trial = new Trial(options);
                await (options.Command == "border" ? trial.ShowBorderAsync() : trial.RunAsync());
                result = 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
            }
            app.Shutdown();
        };
        app.Run();
        return result;
    }
}
