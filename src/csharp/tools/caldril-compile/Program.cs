using Caldril.Tools.CompileTool;

var application = CompileToolApplication.CreateDefault(
    Console.Out,
    Console.Error,
    Environment.CurrentDirectory);
return await application.RunAsync(args).ConfigureAwait(false);
