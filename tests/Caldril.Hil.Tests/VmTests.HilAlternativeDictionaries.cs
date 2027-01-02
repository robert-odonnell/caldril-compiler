using Caldril.Diagnostics;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-006(53)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesDictionaryViewsKeepWritesAndReadTheActualValue(int level)
    {
        const string source = """
            interface Q { [key:string]:any }
            class T {
                query:Q = {};
                uri():string {
                    const q:{ b64?:number; sid?:string } = this.query;
                    q.b64 = 1;
                    return String(q.sid);
                }
            }
            const t = new T();
            console.log(t.uri(), JSON.stringify(t.query));
            t.query["sid"] = 5;
            console.log(t.uri(), JSON.stringify(t.query));
            """;
        await CheckRewrite(level, source, "undefined {\"b64\":1}\n5 {\"b64\":1,\"sid\":5}\n");
    }

    // spec: CMP-HIL-006(53)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesDictionaryViewsUseOnlyProvedPresentValues(int level)
    {
        const string source = """
            interface Q { [key:string]:any }
            class T {
                query:Q = {};
                uri():string {
                    const q:{ b64?:number; sid?:string } = this.query;
                    q.b64 = 1;
                    return q.sid === undefined ? "none" : q.sid.toUpperCase();
                }
            }
            const t = new T();
            console.log(t.uri());
            t.query["sid"] = "ok";
            console.log(t.uri());
            """;
        await CheckRewrite(level, source, "none\nOK\n");
    }

    // spec: CMP-HIL-006(53)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesDictionaryViewsPreserveAnEntryAcrossAnotherWrite(int level)
    {
        const string source = """
            interface Q { [key:string]:any }
            function show(d:Q) {
                const q:{n?:number; sid?:string} = d;
                const alias = q;
                alias.n = 1;
                const prior = alias.sid;
                d["sid"] = 5;
                console.log(String(prior), q.sid, alias.n);
            }
            const table:Q = {};
            show(table);
            console.log(JSON.stringify(table));
            """;
        await CheckRewrite(level, source, "undefined 5 1\n{\"n\":1,\"sid\":5}\n");
    }

    public static TheoryData<string> UnprovedDictionaryViews =>
        [
            """
            class T {
                query:Record<string,string> = {};
                uri() {
                    const q:{b64?:number; sid?:string} = this.query;
                    q.b64 = 1;
                    return String(q.sid);
                }
            }
            const t = new T();
            t.uri();
            console.log(t.query["b64"].length);
            """,
            """
            interface Q { [key:string]:any }
            function write(d:Q) {
                const q:{b64?:number} = d;
                q.b64 = 1;
            }
            const table:Record<string,string> = {b64:"x"};
            write(table);
            console.log(table["b64"].length);
            """,
            """
            interface Q { [key:string]:any }
            function write(d:Q) {
                const q:{b64?:number} = d;
                q.b64 = 1;
            }
            const table = {sid:"ok"};
            write(table);
            console.log(JSON.stringify(table));
            """,
            """
            interface Q { readonly [key:string]:any }
            function write(d:Q) {
                const q:{b64?:number} = d;
                q.b64 = 1;
            }
            const table:Q = {};
            write(table);
            """,
            """
            interface Q { [key:string]:any }
            function expose(d:Q) {
                const q:{n?:number; sid?:string} = d;
                q.n = 1;
                return q;
            }
            const table:Q = {sid:5};
            const s = expose(table).sid;
            if (s !== undefined) console.log(s.toUpperCase());
            """,
            """
            interface Q { [key:string]:any }
            class T {
                query:Q = {};
                uri() {
                    const q:{b64?:number; sid?:string} = this.query;
                    q.b64 = 1;
                    return q.sid === undefined ? "none" : q.sid.toUpperCase();
                }
            }
            const t = new T();
            t.query["sid"] = 5;
            try { console.log(t.uri()); } catch { console.log("threw"); }
            """,
            """
            interface Q { [key:string]:any }
            class T {
                query:Q = {};
                uri() {
                    const q:{sid?:string} = this.query;
                    if (q.sid === undefined) return "none";
                    this.query["sid"] = 7;
                    return q.sid.toUpperCase();
                }
            }
            const t = new T();
            t.query["sid"] = "ok";
            try { console.log(t.uri()); } catch { console.log("threw"); }
            """,
        ];

    // spec: CMP-HIL-006(53)
    [Theory]
    [MemberData(nameof(UnprovedDictionaryViews))]
    public void HilAlternativesDictionaryViewsKeepUnprovedReadsAndWritesRefused(string source)
    {
        foreach (var level in new[] { 2, 3, 4 })
        {
            var app = Rewritten(level, source);
            Assert.Null(app.Image);
            Assert.Contains(app.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
        }
    }

    // spec: CMP-HIL-006(53)
    [Theory]
    [InlineData("return q.sid?.toUpperCase() ?? 'none';")]
    [InlineData("return undefined === q.sid ? 'none' : q.sid.toUpperCase();")]
    [InlineData("if (q.sid === undefined) return 'none'; return q.sid.toUpperCase();")]
    [InlineData("if (q.sid) return q.sid.toUpperCase(); return 'none';")]
    public async Task HilAlternativesDictionaryViewsCheckTheReceiverJustBeforeTheRead(string body)
    {
        var source = $$"""
            interface Q { [key:string]:any }
            class T {
                query:Q = {};
                label = "key";
                show():string {
                    const q:{n?:number; sid?:string} = this.query;
                    q.n = 3;
                    {{body}}
                }
            }
            const t = new T();
            console.log(t.label, t.show());
            t.query["sid"] = "abc";
            console.log(t.show());
            """;
        foreach (var level in new[] { 2, 3, 4 }) await CheckRewrite(level, source, "key none\nABC\n");
    }

    // spec: CMP-HIL-006(53)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task HilAlternativesDictionaryViewsUseTheScalarTypeTestOnTheActualValue(int level)
    {
        const string source = """
            interface Q { [key:string]:any }
            class T {
                query:Q = {};
                show():string {
                    const q:{n?:number; sid?:string} = this.query;
                    q.n = 1;
                    return typeof q.sid === "string" ? q.sid.toUpperCase() : "none";
                }
            }
            const t = new T();
            t.query["sid"] = 5;
            console.log(t.show());
            t.query["sid"] = "yes";
            console.log(t.show());
            """;
        await CheckRewrite(level, source, "none\nYES\n");
    }
}
