namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private object? Search(string method, object? receiver, object? pattern, object? change)
    {
        if (Absent(receiver)) throw Fail("Expected a string receiver");
        string name = method == "replaceAll" ? "replace" : method;
        if (pattern is Obj)
        {
            if (method is "replaceAll" or "matchAll" && IsRegExp(pattern) && !TextOf(Get(pattern, "flags")).Contains('g'))
                throw Fail("Expected a global regular expression");
            var custom = Get(pattern, Sym(name));
            if (!Absent(custom)) return name is "replace" or "split" ? Call(custom, pattern, receiver, change) : Call(custom, pattern, receiver);
        }
        var s = Str(receiver);
        if (name is "match" or "search" or "matchAll")
        {
            var re = PatternObject(pattern, name == "matchAll" ? "g" : U);
            return Call(Get(re, Sym(name)), re, s);
        }
        if (name == "split")
        {
            uint limit = change == U ? uint.MaxValue : UInt(Num(change));
            string separator = Str(pattern);
            if (limit == 0) return Create("Array");
            if (pattern == U) return ArrayOf([s]);
            IEnumerable<string> parts = separator == "" ? s.Select(c => c.ToString()) : s.Split(separator, StringSplitOptions.None);
            return ArrayOf(parts.Take((int)Math.Min(limit, int.MaxValue)));
        }
        string needle = Str(pattern);
        IEnumerable<Obj> Occurrences()
        {
            for (int start = 0; start <= s.Length;)
            {
                int pos = s.IndexOf(needle, start, StringComparison.Ordinal);
                if (pos < 0) break;
                var item = ArrayOf([needle]);
                Put(item, "index", (double)pos);
                yield return item;
                if (method != "replaceAll") break;
                start = pos + Math.Max(1, needle.Length);
            }
        }
        return Replace(s, change, Occurrences());
    }

    private Obj Species(Obj obj, Obj fallback)
    {
        var constructor = Get(obj, "constructor");
        if (fallback == arrayConstructor && constructor is Obj other && origins.TryGetValue(other, out var origin) &&
            origin != realm && other == origin.ArrayConstructor) return fallback;
        var species = constructor == U ? U : Get(Require(constructor), Sym("species"));
        if (Absent(species)) return fallback;
        if (species is Obj fn && constructors.ContainsKey(fn)) return fn;
        throw Fail("Invalid species");
    }

    private object? RegExpMethod(string method, Obj re, string s, object? change)
    {
        if (method == "search")
        {
            var last = Get(re, "lastIndex");
            if (!SameValue(last, 0d)) Put(re, "lastIndex", 0d);
            var match = RegExpExec(re, s);
            if (!SameValue(Get(re, "lastIndex"), last)) Put(re, "lastIndex", last);
            return match == null ? -1d : Get(match, "index");
        }
        if (method == "replace" && !Callable(change)) change = Str(change);
        var ctor = method is "split" or "matchAll" ? Species(re, regexp) : null;
        string flags = Str(Get(re, "flags"));
        bool all = flags.Contains('g'), full = flags.Contains('u') || flags.Contains('v');
        if (method == "split")
        {
            var split = Construct(ctor, [re, flags.Contains('y') ? flags : flags + "y"]);
            return Split(split, s, full, change == U ? uint.MaxValue : UInt(Num(change)));
        }
        if (method == "matchAll")
        {
            var copy = Construct(ctor, [re, flags]);
            Put(copy, "lastIndex", (double)Math.Max(0, Int(Get(re, "lastIndex"))));
            return Iterator(Matches(copy, s, all, full), "RegExp String Iterator");
        }
        if (all) Put(re, "lastIndex", 0d);
        if (method == "replace") return Replace(s, change, Matches(re, s, all, full).ToList());
        if (!all) return RegExpExec(re, s);
        var result = Create("Array");
        while (RegExpExec(re, s) is { } match)
        {
            var text = Str(Get(match, "0"));
            Append(result, text);
            if (text.Length == 0) AdvanceIndex(re, s, full);
        }
        return result.Length == 0 ? null : result;
    }

    private void AdvanceIndex(Obj re, string s, bool full)
    {
        long start = Math.Max(0, Int(Get(re, "lastIndex")));
        Put(re, "lastIndex", start >= s.Length ? start + 1d : (double)Pattern.Next(s, (int)start, full));
    }

    private IEnumerable<Obj> Matches(Obj re, string s, bool all, bool full)
    {
        while (RegExpExec(re, s) is { } match)
        {
            if (all && Str(Get(match, "0")).Length == 0) AdvanceIndex(re, s, full);
            yield return match;
            if (!all) yield break;
        }
    }

    private Obj Split(Obj re, string s, bool full, uint limit)
    {
        var parts = Create("Array");
        if (limit == 0 || s.Length == 0 && RegExpExec(re, s) != null) return parts;
        int start = 0, atIndex = 0;
        while (atIndex < s.Length)
        {
            Put(re, "lastIndex", (double)atIndex);
            var match = RegExpExec(re, s);
            int end = match == null ? start : (int)Math.Clamp(Int(Get(re, "lastIndex")), 0, s.Length);
            if (end == start) { atIndex = Pattern.Next(s, atIndex, full); continue; }
            Append(parts, s[start..atIndex]);
            if (parts.Length == limit) return parts;
            start = atIndex = end;
            long count = LengthOf(match);
            for (long i = 1; i < count; i++)
            {
                Append(parts, Get(match, Index(i)));
                if (parts.Length == limit) return parts;
            }
        }
        Append(parts, s[start..]);
        return parts;
    }
}
