namespace Caldril.Compiler.Tests.Driver;

// The allocation budgets count what the compiling thread allocated (OneThreadCompilation),
// so they no longer need the process to themselves. The collection is left serial only so
// that the suite runs in the order it did; nothing these tests assert depends on it.
[CollectionDefinition("Resource budgets", DisableParallelization = true)]
public sealed class ResourceBudgetCollection;
