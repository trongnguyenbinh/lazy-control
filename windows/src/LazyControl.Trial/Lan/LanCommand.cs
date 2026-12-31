using LazyControl.Core;

namespace LazyControl.Trial.Lan;

public static class LanCommand
{
    public const string Word = "lan";
    private const string KeyName = "LazyControl.Trial";
    private const string Usage = "Commands: lan <path of adb.exe> pair | click | drag | stop, and lan forget";

    public static async Task<int> RunAsync(string[] arguments)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), KeyName);
        using var stop = new CancellationTokenSource();
        void Leave(object? sender, ConsoleCancelEventArgs pressed)
        {
            pressed.Cancel = true;
            stop.Cancel();
        }
        Console.CancelKeyPress += Leave;
        try
        {
            if (arguments is ["forget"])
            {
                TrialPc.Forget(folder, KeyName);
                Console.WriteLine($"The identity of this tool is deleted. On the device, remove {TrialPc.Name} too.");
                return 0;
            }
            if (arguments is not [var path, "pair" or "click" or "drag" or "stop"])
            {
                Console.WriteLine(Usage);
                return 1;
            }
            var adb = Adb.At(path);
            await adb.StartAsync(stop.Token);
            using var pc = new TrialPc(folder, KeyName);
            var trial = new LanTrial(pc, adb, new(), Console.WriteLine);
            await (arguments[1] switch
            {
                "pair" => trial.PairAsync(ConfirmAsync, stop.Token),
                "click" => trial.ClickAsync(stop.Token),
                "drag" => trial.DragAsync(stop.Token),
                _ => trial.StopAsync(stop.Token)
            });
            return 0;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            Console.WriteLine("Stopped.");
            return 1;
        }
        catch (Exception error)
        {
            Console.WriteLine(error is TrialException ? error.Message : $"{error.GetType().Name}: {error.Message}");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= Leave;
        }
    }

    private static async Task<bool> ConfirmAsync(string name, string digits, CancellationToken cancellationToken)
    {
        Console.WriteLine($"{name} must show the same digits: {digits[..3]} {digits[3..]}");
        Console.WriteLine("Choose Digits match there. Then type y here and press Enter. Anything else cancels.");
        var answer = await Task.Run(Console.ReadLine, CancellationToken.None).WaitAsync(cancellationToken);
        return answer?.Trim().Equals("y", StringComparison.OrdinalIgnoreCase) == true;
    }
}
