using System.Runtime.CompilerServices;

namespace Caldril.Rmod;

/// <summary>
/// Names the field a module decoder reads, for the message of a refusal. Every field of every
/// function has a name, and a valid module needs none of them, so a decoder may leave them out
/// (<see cref="Omit"/>) and decode a refused module again with them.
/// </summary>
[InterpolatedStringHandler]
internal struct WireLabel
{
    [ThreadStatic] private static bool omitted;

    private string? text;

    public WireLabel(int literalLength, int formattedCount, out bool isBuilt) => isBuilt = !omitted;

    private WireLabel(string text) => this.text = text;

    public static implicit operator WireLabel(string text) => new(text);

    public void AppendLiteral(string value) => text += value;

    public void AppendFormatted<T>(T value) => text += $"{value}";

    public override readonly string ToString() => text ?? string.Empty;

    /// <summary>Leaves out the names on this thread until the scope ends.</summary>
    internal static OmissionScope Omit() => new(true);

    internal readonly ref struct OmissionScope
    {
        private readonly bool previous;

        internal OmissionScope(bool omit)
        {
            previous = omitted;
            omitted = omit;
        }

        public void Dispose() => omitted = previous;
    }
}
