using System.Collections.Immutable;
using System.Text;

namespace Caldril.Modules;

// A library's declarations, as importers written in its source language read them
// (RMOD section DECLARATIONS, RMOD-SECTIONS-009). A
// TypeScript library project writes one: per export scope (one of its files, by its
// project-relative path), the scope's declarations as TypeScript text, which an importing
// TypeScript project parses and checks against as its view of the library. The section is part of
// the module, so the digest every importer pins covers it (VM-LOAD-012). The VM reads it only to
// check its structure; nothing at run time depends on it. Every use of a declaration still lowers
// to the import the EXPORTS contract names, and the loader still matches every import against
// that contract.
public enum DeclarationsLanguage : byte
{
    TypeScript = 1,
}

// One export scope: its name (a TypeScript project's file path) and its declarations text, which
// may be empty for a scope that exports nothing.
public sealed record ModuleDeclarationScope(string Name, string Text);

public sealed record ModuleDeclarations(DeclarationsLanguage Language, ImmutableArray<ModuleDeclarationScope> Scopes)
{
    public ModuleDeclarationScope? Scope(string name) => Scopes.FirstOrDefault(scope => scope.Name == name);
}

public static class ModuleDeclarationsSection
{
    private const ushort Schema = 1;

    // u16 schema 1, u16 flags 0, u8 language, varu scope count (at least 1),
    // then per scope a u32 name and a u32 text (STRINGS), names non-empty and strictly ascending
    // by their UTF-8 bytes.
    public static byte[] Encode(ModuleImage image, Func<string, uint> intern)
    {
        var declarations = image.Declarations ?? throw new InvalidOperationException("The module has no declarations.");
        var problem = Problem(declarations);
        if (problem is not null)
            throw new InvalidOperationException($"DECLARATIONS {problem}.");
        var output = new List<byte>();
        void U16(ushort value) { output.Add((byte)value); output.Add((byte)(value >> 8)); }
        void U32(uint value) { for (var shift = 0; shift < 32; shift += 8) output.Add((byte)(value >> shift)); }
        void VarU(ulong value)
        {
            do
            {
                var next = (byte)(value & 0x7F);
                value >>= 7;
                output.Add(value == 0 ? next : (byte)(next | 0x80));
            }
            while (value != 0);
        }
        U16(Schema);
        U16(0);
        output.Add((byte)declarations.Language);
        VarU(checked((ulong)declarations.Scopes.Length));
        foreach (var scope in declarations.Scopes)
        {
            U32(intern(scope.Name));
            U32(intern(scope.Text));
        }
        return [.. output];
    }

    public static ModuleDeclarations Decode(ModuleImage image, ReadOnlySpan<byte> payload)
    {
        var bytes = payload.ToArray();
        var position = 0;
        byte Byte() => position < bytes.Length ? bytes[position++] : throw Invalid("payload");
        ushort U16() => (ushort)(Byte() | Byte() << 8);
        uint U32() => Byte() | (uint)Byte() << 8 | (uint)Byte() << 16 | (uint)Byte() << 24;
        ulong VarU()
        {
            ulong value = 0;
            for (var shift = 0; shift < 64; shift += 7)
            {
                var next = Byte();
                value |= (ulong)(next & 0x7F) << shift;
                if ((next & 0x80) == 0)
                    return value;
            }
            throw Invalid("varu");
        }
        if (U16() != Schema || U16() != 0)
            throw Invalid("schema");
        var language = (DeclarationsLanguage)Byte();
        if (!Enum.IsDefined(language))
            throw Invalid("language");
        var count = VarU();
        if (count == 0 || count > (ulong)image.Strings.Count)
            throw Invalid("scope count");
        var scopes = ImmutableArray.CreateBuilder<ModuleDeclarationScope>((int)count);
        for (ulong index = 0; index < count; index++)
        {
            var name = U32();
            var text = U32();
            if (name >= (uint)image.Strings.Count || text >= (uint)image.Strings.Count)
                throw Invalid("string");
            scopes.Add(new ModuleDeclarationScope(image.Strings.Values[(int)name], image.Strings.Values[(int)text]));
        }
        if (position != bytes.Length)
            throw Invalid("trailing bytes");
        var declarations = new ModuleDeclarations(language, scopes.MoveToImmutable());
        if (Problem(declarations) is { } problem)
            throw Invalid(problem);
        return declarations;
    }

    // What makes the declarations invalid, or null: no scope, an unknown language, an empty
    // name, or names out of their strictly ascending UTF-8 order.
    public static string? Problem(ModuleDeclarations declarations)
    {
        if (!Enum.IsDefined(declarations.Language))
            return "language is unknown";
        if (declarations.Scopes.IsDefaultOrEmpty)
            return "has no scope";
        byte[]? previous = null;
        foreach (var scope in declarations.Scopes)
        {
            if (scope is null || string.IsNullOrEmpty(scope.Name) || scope.Text is null)
                return "scope is incomplete";
            var name = Encoding.UTF8.GetBytes(scope.Name);
            if (previous is not null && previous.AsSpan().SequenceCompareTo(name) >= 0)
                return "scope names are not strictly ascending";
            previous = name;
        }
        return null;
    }

    private static InvalidDataException Invalid(string what) => new($"DECLARATIONS {what} is invalid.");
}

public static partial class ModuleVerifier
{
    // DECLARATIONS (RMOD-SECTIONS-009): a known language, at least one scope, and
    // non-empty scope names strictly ascending by their UTF-8 bytes. What the text says is the
    // importing compiler's to check against the contract; the loader never reads it.
    private static void VerifyDeclarations(ModuleImage image, ImmutableArray<string>.Builder errors)
    {
        if (image.Declarations is not { } declarations)
            return;
        ChargeWork();
        if (ModuleDeclarationsSection.Problem(declarations) is { } problem)
            errors.Add($"DECLARATIONS {problem}.");
    }
}
