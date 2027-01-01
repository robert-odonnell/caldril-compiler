namespace Caldril.Tools.CompileTool;

public abstract record CompileToolCommand;

public sealed record HelpCommand(string? Topic = null) : CompileToolCommand;

public sealed record StatusCommand : CompileToolCommand;
