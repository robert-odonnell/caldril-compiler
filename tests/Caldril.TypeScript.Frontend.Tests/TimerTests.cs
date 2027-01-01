namespace Caldril.TypeScript.Frontend.Tests;

public sealed class TimerTests
{
    // Delay and callback arguments run before registration.
    [Fact]
    public async Task TimersCaptureArgumentsAndRunAfterEntryReturns()
    {
        var compiled = await Toolchain.CompileAsync("""
            let n = 0;
            function next(): number { return ++n; }
            function show(a: number, b: number): void { console.log(a, b, n); }
            setTimeout(show, next(), next(), next(), next());
            console.log(n);
            n = 9;
            console.log("entry");
            """);
        Assert.True(compiled.Succeeded, string.Join("\n", compiled.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compiled.Image!, nameof(TimersCaptureArgumentsAndRunAfterEntryReturns), [], grantClock: true);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("4\nentry\n2 3 9\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // Resolve callback parameter types with the ported checker.
    [Fact]
    public async Task InlineCallbackRunsWithItsCheckedParameters()
    {
        var compiled = await Toolchain.CompileAsync("""
            setTimeout((n: number, s: string) => console.log(n, s), 0, 3, "x");
            """);
        Assert.True(compiled.Succeeded, string.Join("\n", compiled.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compiled.Image!, nameof(InlineCallbackRunsWithItsCheckedParameters), [], grantClock: true);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3 x\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // Both clear functions share the active registrations.
    [Fact]
    public async Task ClearBeforeStartWhileParkedAndFromCallback()
    {
        var compiled = await Toolchain.CompileAsync("""
            const first = setInterval(() => console.log("cancelled"), 0);
            clearTimeout(first);
            clearInterval(first);
            const parked = setTimeout(() => console.log("late"), 2147483647);
            let ticks = 0;
            const self = setInterval(() => {
                console.log(++ticks);
                if (ticks === 2) clearTimeout(self);
            }, -0.5);
            const other = setInterval(() => console.log("other"), -1);
            setTimeout(() => {
                clearInterval(parked);
                clearTimeout(other);
                clearInterval(0.5);
                clearTimeout(NaN);
            });
            """);
        Assert.True(compiled.Succeeded, string.Join("\n", compiled.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compiled.Image!, nameof(ClearBeforeStartWhileParkedAndFromCallback), [], grantClock: true);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1\nother\n2\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // A rest callback receives a fresh array on each tick,
    // and a timeout retires before another callback can clear its old handle.
    [Theory]
    [InlineData("number[]")]
    [InlineData("[number, number]")]
    public async Task RestArgumentsAreCapturedAtRegistrationAndCopiedAtEachTick(string arrayType)
    {
        var compiled = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, $$"""
            let ticks = 0;
            const values: {{arrayType}} = [1, 2];
            const expired = globalThis.setTimeout(() => console.log("first"));
            function tick(...items: number[]): void {
                console.log(items[0], items[1]);
                items[0] = 8;
                if (++ticks === 2) clearInterval(interval);
                clearInterval(expired);
            }
            const interval = globalThis.setInterval(tick, undefined, ...values);
            values[0] = 9;
            """);
        Assert.True(compiled.Succeeded, string.Join("\n", compiled.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compiled.Image!, nameof(RestArgumentsAreCapturedAtRegistrationAndCopiedAtEachTick), [], grantClock: true);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("first\n1 2\n1 2\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // Unqualified shadowing and qualified access use symbol identity.
    [Fact]
    public async Task ClearingAPendingTimerStopsItsCallback()
    {
        var compiled = await Toolchain.CompileAsync("""
            function example(): void {
                function setTimeout(): number { return 42; }
                console.log(setTimeout());
                const pending = globalThis.setTimeout(() => console.log("late"), 1);
                clearInterval(pending);
                clearTimeout(undefined);
            }
            example();
            """);
        Assert.True(compiled.Succeeded, string.Join("\n", compiled.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compiled.Image!, nameof(ClearingAPendingTimerStopsItsCallback), [], grantClock: true);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("42\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // A handle or a delay of a constrained type parameter is a number or absent.
    [Fact]
    public async Task HandlesAndDelaysOfAConstrainedParameter()
    {
        var compiled = await Toolchain.CompileAsync("""
            function stop<T extends number | undefined>(handle: T): void { clearTimeout(handle); }
            function halt<T extends number>(handle: T): void { clearInterval(handle); }
            class Held<T extends number | undefined> { constructor(public handle: T) {} stop() { clearTimeout(this.handle); } }
            function wait<T extends number | undefined>(ms: T, text: string): void { setTimeout(() => console.log(text), ms); }
            const late = () => console.log("late");
            stop(setTimeout(late, 1));
            stop(undefined);
            halt(setInterval(late, 1));
            new Held(setTimeout(late, 1)).stop();
            new Held(undefined).stop();
            wait(undefined, "first");
            wait(5, "second");
            """);
        Assert.True(compiled.Succeeded, string.Join("\n", compiled.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compiled.Image!, nameof(HandlesAndDelaysOfAConstrainedParameter), [], grantClock: true);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("first\nsecond\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // The delay counts from the call, so the clock grant is checked there.
    // spec: VM-FIBER-009(4)
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ATimerWithoutTheClockTrapsAtTheCall(int ms)
    {
        var run = await Toolchain.CompileAndRunAsync($"setTimeout(() => console.log(1), {ms}); console.log(\"after\");", expectedTrap: "GrantMissing");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("GrantMissing", run.StandardError);
        Assert.Empty(run.StandardOutput);
    }

    // No string evaluation or unchecked callback invocation.
    // spec: CMP-HIL-006(18)
    [Theory]
    [InlineData("setTimeout('print(1)', 0)", "setTimeout")]
    [InlineData("setInterval((n: number) => n, 0, 'wrong')", "setInterval")]
    [InlineData("setTimeout((n: number) => n, 0)", "setTimeout")]
    [InlineData("const xs: string[] = ['no']; setInterval((...ns: number[]) => ns.length, 0, ...xs);", "setInterval")]
    [InlineData("function later<T>(v: T) { setTimeout((x: T) => x, 0); } later(1);", "setTimeout")]
    [InlineData("globalThis.setTimeout((n:number)=>console.log(n), 1, ...['a'])", "setTimeout")]
    public async Task RefusesUnsupportedHandlerOrArguments(string source, string name)
    {
        var compiled = await Toolchain.CompileAsync(source);
        Assert.False(compiled.Succeeded);
        Assert.Contains(compiled.Diagnostics.Items, d => d.Message.Contains(name));
    }
}
