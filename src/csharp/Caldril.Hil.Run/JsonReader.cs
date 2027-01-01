using System.Text;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private sealed class JsonReader(Machine m, string text)
    {
        private int pos;
        private char Current => pos == text.Length ? '\0' : text[pos];
        private Thrown Invalid() => m.Fail("Invalid JSON", "SyntaxError");
        private void Space() { while (Current is ' ' or '\t' or '\n' or '\r') pos++; }
        private bool Take(char c)
        {
            if (Current != c) return false;
            pos++;
            return true;
        }
        private void Need(char c) { if (!Take(c)) throw Invalid(); }
        internal string String()
        {
            Need('"');
            var b = new StringBuilder();
            while (!Take('"'))
            {
                if (Current < ' ') throw Invalid();
                if (!Take('\\')) { b.Append(text[pos++]); continue; }
                if (pos == text.Length) throw Invalid();
                char c = text[pos++];
                if (c == 'u')
                {
                    int value = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        if (!char.IsAsciiHexDigit(Current)) throw Invalid();
                        value = 16 * value + Digits.IndexOf(char.ToLowerInvariant(text[pos++]));
                    }
                    b.Append((char)value);
                }
                else b.Append(c switch
                {
                    '"' or '\\' or '/' => c, 'b' => '\b', 'f' => '\f', 't' => '\t',
                    'r' => '\r', 'n' => '\n', _ => throw Invalid()
                });
            }
            return b.ToString();
        }
        private void DecimalDigits()
        {
            if (!char.IsAsciiDigit(Current)) throw Invalid();
            while (char.IsAsciiDigit(Current)) pos++;
        }
        private object? Primitive()
        {
            int start = pos;
            if (Current == '"') return String();
            if (Current is 't' or 'f' or 'n')
            {
                string token = Current == 'n' ? "null" : Current == 't' ? "true" : "false";
                foreach (char c in token) Need(c);
                return token == "null" ? null : token == "true";
            }
            Take('-');
            if (!Take('0')) DecimalDigits();
            if (Take('.')) DecimalDigits();
            if (Take('e') || Take('E'))
            {
                if (!Take('-')) Take('+');
                DecimalDigits();
            }
            return double.Parse(text.AsSpan(start, pos - start), NumberStyles.Float, InvariantCulture);
        }

        private readonly Dictionary<(Obj, string), (object? Value, string? Text)> sources = [];
        private void Read(Obj holder, string key, bool record)
        {
            m.Tick();
            Space();
            int start = pos;
            object? value;
            if (Current is '[' or '{')
            {
                m.Enter();
                bool array = text[pos++] == '[';
                char end = array ? ']' : '}';
                var obj = m.Create(array ? "Array" : "Object");
                Space();
                if (!Take(end))
                {
                    do
                    {
                        Space();
                        string name = array ? Index(obj.Length) : String();
                        Space();
                        if (!array) Need(':');
                        Read(obj, name, record);
                        Space();
                    } while (Take(','));
                    Need(end);
                }
                value = obj;
                m.depth--;
            }
            else value = Primitive();
            if (record) sources[(holder, key)] = (value, value is Obj ? null : text[start..pos]);
            m.Data(holder, key, value, A.Ordinary);
        }

        internal object? Parse(object? reviver)
        {
            var root = m.Create();
            int depth = m.depth;
            try { Read(root, "", m.Callable(reviver)); }
            finally { m.depth = depth; }
            Space();
            if (pos != text.Length) throw Invalid();
            if (!m.Callable(reviver)) return m.Get(root, "");
            return Revive(root, "", true);

            object? Revive(Obj holder, string key, bool same)
            {
                m.Enter();
                try
                {
                    var value = m.Get(holder, key);
                    var context = m.Create();
                    var source = sources.GetValueOrDefault((holder, key));
                    same &= SameValue(value, source.Value);
                    if (same && source.Text != null) m.Data(context, "source", source.Text, A.Ordinary);
                    if (value is Obj obj)
                    {
                        void Replace(string k)
                        {
                            var replacement = Revive(obj, k, same);
                            if (replacement == U) m.Delete(obj, k);
                            else m.TryDefine(obj, k, new(replacement));
                        }
                        if (m.IsArray(obj))
                        {
                            long count = m.LengthOf(obj);
                            for (long i = 0; i < count; i++) { m.Tick(); Replace(Index(i)); }
                        }
                        else
                        {
                            var keys = m.Keys(obj).Where(k => k.Kind == Caldril.Shapes.KeyKind.Text &&
                                m.Own(obj, k)?.Enumerable == true).ToArray();
                            foreach (var k in keys) Replace(k.Name);
                        }
                    }
                    return m.Call(reviver, holder, key, value, context);
                }
                finally { m.depth--; }
            }
        }
    }
}
