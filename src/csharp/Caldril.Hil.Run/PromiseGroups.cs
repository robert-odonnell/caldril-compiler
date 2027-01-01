namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Obj Combine(string kind, Obj ctor, object? input)
    {
        var result = NewCapability(ctor);
        var values = Create("Array");
        int pending = 1;
        void Completed()
        {
            if (--pending != 0 || kind == "race") return;
            if (kind == "any")
            {
                var error = Error("AggregateError", "All promises were rejected");
                Data(error, "errors", values);
                Call(result.Reject, U, error);
            }
            else Call(result.Resolve, U, values);
        }
        try
        {
            var resolve = Get(ctor, "resolve");
            if (!Callable(resolve)) throw Fail("Expected a resolve method");
            var cursor = Open(input);
            foreach (var item in cursor.All())
            {
                try
                {
                    var index = Index(values.Length);
                    if (kind != "race") Append(values, U);
                    var p = Call(resolve, ctor, item);
                    bool used = false;
                    pending++;
                    Obj Handler(bool reject)
                    {
                        if (kind == "race" || kind == "all" && reject || kind == "any" && !reject)
                            return reject ? result.Reject : result.Resolve;
                        return Native("", 1, (_, a) =>
                        {
                            if (used) return U;
                            used = true;
                            object? value = Arg(a);
                            if (kind == "allSettled")
                            {
                                var record = Create();
                                Data(record, "status", reject ? "rejected" : "fulfilled", A.Ordinary);
                                Data(record, reject ? "reason" : "value", value, A.Ordinary);
                                value = record;
                            }
                            Data(values, index, value, A.Ordinary);
                            Completed();
                            return U;
                        });
                    }
                    Call(Get(p, "then"), p, Handler(false), Handler(true));
                }
                catch (Thrown) { try { cursor.Close(); } catch (Thrown) { } throw; }
            }
            Completed();
        }
        catch (Thrown e) { Call(result.Reject, U, e.Value); }
        return result.Object;
    }
}
