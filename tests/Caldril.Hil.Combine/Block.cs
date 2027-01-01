namespace Caldril.Hil.Combine;

internal sealed partial record Block(string Name, string Source)
{
    internal static readonly Block[] All = [.. Members(), .. Callbacks(), .. Library()];

    // A callback can either finish normally or throw at the same point.
    internal Block Render(bool throws)
    {
        if (!Source.Contains('@', StringComparison.Ordinal)) return this;
        if (!throws) return this with { Source = Source.Replace("@", "", StringComparison.Ordinal) };
        var body = Source.Replace("@", "if (n >= 0) { console.log('throw'); throw n; }", StringComparison.Ordinal);
        return new(Name + "-throw", "try {\n" + body + "\n} catch (e) { console.log('caught', e); }");
    }
}
