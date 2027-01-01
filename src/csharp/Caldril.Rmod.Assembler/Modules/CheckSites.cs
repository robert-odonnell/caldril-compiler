using System.Buffers.Binary;
using System.Collections.Immutable;
using Caldril.Bytecode;

namespace Caldril.Modules;

// spec: RMOD-SECTIONS-012(1)
public readonly record struct CheckSite(uint File, uint Line, uint Column, uint EndLine, uint EndColumn,
    uint Reason, TrapCode Code, bool Unpositioned = false);

internal static class CheckSites
{
    private const int Size = 30;
    private const int ShortSize = 10;
    private const int Limit = 65536;

    internal static string? Problem(ModuleStringPool strings, CheckSite row)
    {
        if (!row.Unpositioned && (row.File >= strings.Count || string.IsNullOrEmpty(strings.Values[(int)row.File])) ||
            row.Reason >= strings.Count || string.IsNullOrEmpty(strings.Values[(int)row.Reason]))
            return "SITES requires a file and a reason";
        if (row.Unpositioned
            ? (row.File | row.Line | row.Column | row.EndLine | row.EndColumn) != 0
            : row.Line == 0 || row.Column == 0 || row.EndColumn == 0 || row.EndLine < row.Line ||
            (row.Line == row.EndLine && row.EndColumn < row.Column))
            return "SITES has an invalid source range";
        return row.Code is TrapCode.InvalidArray or TrapCode.NullDeref or TrapCode.TypeMismatch or TrapCode.FellOffEnd
            ? null : "SITES has an invalid check code";
    }

    internal static void Verify(ModuleImage image, ImmutableArray<string>.Builder errors)
    {
        if (image.Sites.IsDefault || image.Sites.Length > Limit)
        {
            errors.Add("SITES has an invalid row count");
            return;
        }
        foreach (var row in image.Sites)
            if (Problem(image.Strings, row) is { } message)
            {
                errors.Add(message);
                return;
            }
    }

    internal static ImmutableArray<CheckSite> Read(ModuleImage image, ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 8 || Read32(bytes) is not (1 or 2))
            throw new InvalidDataException("SITES header is invalid.");
        var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        if (count is 0 or > Limit || bytes.Length < 8 + count * ShortSize)
            throw new InvalidDataException("SITES count or length is invalid.");
        var rows = ImmutableArray.CreateBuilder<CheckSite>((int)count);
        var shortAllowed = Read32(bytes) == 2;
        var offset = 8;
        for (var i = 0; i < count; i++)
        {
            var row = bytes[offset..];
            if (row.Length < ShortSize)
                throw new InvalidDataException("SITES row is truncated.");
            var size = Read32(row);
            var compact = shortAllowed && size == ShortSize - 4;
            if (!compact && (size != Size - 4 || row.Length < Size))
                throw new InvalidDataException("SITES row size is invalid.");
            offset += compact ? ShortSize : Size;
            var site = compact
                ? new CheckSite(0, 0, 0, 0, 0, Read32(row[4..]),
                    (TrapCode)BinaryPrimitives.ReadUInt16LittleEndian(row[8..]), Unpositioned: true)
                : new CheckSite(Read32(row[4..]), Read32(row[8..]), Read32(row[12..]), Read32(row[16..]),
                Read32(row[20..]), Read32(row[24..]), (TrapCode)BinaryPrimitives.ReadUInt16LittleEndian(row[28..]));
            if (Problem(image.Strings, site) is { } message)
                throw new InvalidDataException(message);
            rows.Add(site);
        }
        if (shortAllowed && !rows.Any(static row => row.Unpositioned))
            throw new InvalidDataException("SITES schema 2 requires a short row.");
        if (offset != bytes.Length)
            throw new InvalidDataException("SITES has trailing data.");
        return rows.MoveToImmutable();

        static uint Read32(ReadOnlySpan<byte> row) => BinaryPrimitives.ReadUInt32LittleEndian(row);
    }

    internal static byte[] Write(ImmutableArray<CheckSite> rows)
    {
        var compact = rows.Count(static row => row.Unpositioned);
        var bytes = new byte[8 + Size * (rows.Length - compact) + ShortSize * compact];
        var offset = 0;
        Put(compact == 0 ? 1u : 2u);
        Put((uint)rows.Length);
        foreach (var row in rows)
        {
            Put(row.Unpositioned ? ShortSize - 4u : Size - 4u);
            if (!row.Unpositioned)
            {
                Put(row.File);
                Put(row.Line);
                Put(row.Column);
                Put(row.EndLine);
                Put(row.EndColumn);
            }
            Put(row.Reason);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset), (ushort)row.Code);
            offset += 2;
        }
        return bytes;

        void Put(uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), value);
            offset += 4;
        }
    }
}
