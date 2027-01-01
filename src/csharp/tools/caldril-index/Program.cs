using Caldril.Tools.IndexTool;

if (args is not ["index", ..])
    return IndexToolApplication.Run(args, Console.Out, Console.Error);

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += OnCancel;
try
{
    return IndexToolApplication.Run(args, Console.Out, Console.Error, cancellation.Token);
}
finally
{
    Console.CancelKeyPress -= OnCancel;
}

void OnCancel(object? sender, ConsoleCancelEventArgs e)
{
    e.Cancel = true;
    cancellation.Cancel();
}
