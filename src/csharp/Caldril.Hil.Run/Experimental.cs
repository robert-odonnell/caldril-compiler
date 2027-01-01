namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // TypeScript wraps parameter decorators before handing the whole list
    // to Reflect.decorate. The wrapper ignores the parameter decorator's result.
    private Obj Experimental(Frame env, Op op, ClassValue info, Obj ctor, MemberSite site, string kind)
    {
        var target = site.IsStatic || kind == "class" ? ctor : info.Prototype;
        var key = kind == "class" ? U : KeyValue(site.Key);
        List<object?> list = [];
        foreach (var part in op.Parts)
        {
            var fn = Value(env, part.Value);
            if (part.Kind == PartKind.Member)
            {
                var reflect = Get(global, "Reflect");
                var metadata = Absent(reflect) ? U : Get(reflect, "metadata");
                if (Callable(metadata)) list.Add(Call(metadata, reflect, part.Name, fn));
            }
            else if (part.Key != null)
            {
                var index = Value(env, part.Key);
                list.Add(Native("", 2, (_, args) =>
                {
                    Call(fn, U, Arg(args), Arg(args, 1), index);
                    return U;
                }));
            }
            else list.Add(fn);
        }
        object? current = kind == "class" ? ctor : kind == "field" ? U : Descriptor(Own(target, site.Key));
        var host = Get(global, "Reflect");
        var decorate = Absent(host) ? U : Get(host, "decorate");
        if (Callable(decorate))
        {
            var decorators = ArrayOf(list);
            current = kind == "class" ? Call(decorate, host, decorators, ctor)
                : Call(decorate, host, decorators, target, key, current);
        }
        else
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (!Truth(list[i])) continue;
                var result = kind == "class" ? Call(list[i], U, current) : Call(list[i], U, target, key, current);
                if (Truth(result)) current = result;
            }
        }
        if (kind == "class") info.Constructor = Require(current);
        else if (Truth(current) && !DefineChange(target, site.Key, Description(current))) throw Fail("Cannot decorate member");
        return info.Constructor;
    }
}
