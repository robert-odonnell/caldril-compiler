using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Hil.Run.Tests;

public sealed partial class Programs
{
    [Fact]
    public void WeakTargetsAndLiveState()
    {
        const string source = """
            const weak = new WeakMap();
            const cleanup = new FinalizationRegistry(x => console.log("released", x));
            function prepare() {
                const key = { name: "key" };
                weak.set(key, { key });
                cleanup.register(key, "key");
                const cancelled = {};
                cleanup.register(key, "cancelled", cancelled);
                console.log(cleanup.unregister(cancelled));
                const ref = new WeakRef(key);
                return ref;
            }
            function keep() {
                class Data { #n = 32; read() { return this.#n; } }
                const item = new Data();
                weak.set(item, { item });
                return () => weak.get(item).item.read();
            }
            const ref = prepare();
            const read = keep();
            const list = new Set([4, 5]).values();
            const field = { [Symbol("field")]: 12 };
            queueMicrotask(() => {
                Date.now();
                console.log(weak.has(ref.deref()), list.next().value);
            });
            setTimeout(() => {
                Date.now();
                const key = Reflect.ownKeys(field)[0];
                console.log(ref.deref(), read(), list.next().value, field[key]);
            }, 1);
            """;
        var program = HilCompiler.Compile("lifetime", [new("lifetime.js", source)], Library.Value);
        using var output = new StringWriter();
        var result = Runner.Run(program, output, host: new(Now: Collect));
        Assert.Null(result.Error);
        Assert.Equal("true\ntrue 4\nundefined 32 5 12\nreleased key\n", output.ToString().ReplaceLineEndings("\n"));

        static double Collect()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            return 0;
        }
    }

    [Fact]
    public void CapturesKeepArgumentsAndRepeatedLoopInputs()
    {
        const string source = """
            function make(x) {
                return () => { arguments[0]++; return x; };
            }
            const read = make(3);
            const shapes = [{x: 2}, {x: 7}];
            const later = [];
            for (const {x} of shapes.values()) later.push(() => x);
            console.log(read(), read(), later[0](), later[1]());
            """;
        var program = HilCompiler.Compile("captures", [new("captures.js", source)], Library.Value);
        using var output = new StringWriter();
        Assert.Null(Runner.Run(program, output).Error);
        Assert.Equal("4 5 2 7", output.ToString().Trim());
    }
}
