using UpgradeCheck;

const string Usage = """
    Usage: upgrade-check <project.rproj | file.ts>... [-r library.rhil]... [--all] [--zero]

    Lists the places where a program that compiles on both sides of the move to type rules 3 can give
    another answer. Give every project of the system at once, libraries and programs, in any order: generic
    code is judged by the types that the projects give it.

      -r <file>   A library that is not given as a project, built by main's caldril-compile.
      --all       Also list generic code that no given project uses with null or undefined.
      --zero      Also list every number that becomes text ("-0" is now "0"). No type says which can be -0.

    Exit code: 0 nothing found, 1 something found, 2 the check is not complete.
    """;

List<string> inputs = [], references = [];
var (all, zero) = (false, false);
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "-h" or "--help": Console.WriteLine(Usage); return 0;
        case "--all": all = true; break;
        case "--zero": zero = true; break;
        case "-r" when i + 1 < args.Length: references.Add(args[++i]); break;
        case var option when option.StartsWith('-'): Console.Error.WriteLine($"Unknown option '{option}'.\n\n{Usage}"); return 2;
        default: inputs.Add(args[i]); break;
    }
}
if (inputs.Count == 0)
{
    Console.Error.WriteLine(Usage);
    return 2;
}

var program = CheckedInputs.Read(inputs, references);
return Report.Write(program, new Findings(program).Collect(), all, zero, Console.Out);
