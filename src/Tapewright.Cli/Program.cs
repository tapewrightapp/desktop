using Tapewright.Cli;

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    // The first time asks politely. The second time ends this program, but never the recording.
    e.Cancel = !stop.IsCancellationRequested;
    stop.Cancel();
};
return await CommandLine.RunAsync(args, Console.Out, Console.Error, !Console.IsOutputRedirected && !Console.IsErrorRedirected, stop.Token);
