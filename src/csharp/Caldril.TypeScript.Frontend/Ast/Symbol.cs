// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/ast/symbol.go: Symbol
// (flags, name, declarations, valueDeclaration, parent, members, exports, exportSymbol),
// SymbolTable, the InternalSymbolName constants, EscapeAllInternalSymbolNames, and the
// GetExports/GetMembers/GetLocals helpers.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The arenas and atomic ids are replaced by ordinary objects
// and a per-process counter. Its value depends on what the process created before, so it is a
// key in memory only (a private name's symbol-table key included) and never reaches a module
// byte, a diagnostic or a published declaration (CMP-EMIT-013(1)).

namespace Caldril.TypeScript.Frontend.Ast;

internal class Symbol
{
    private static int nextId;

    internal static int ReserveIds(int count) => Interlocked.Add(ref nextId, count) - count + 1;

    public Symbol(SymbolFlags flags, string name) : this(flags, name, Interlocked.Increment(ref nextId)) { }

    protected Symbol(SymbolFlags flags, string name, int id)
    {
        Flags = flags;
        Name = name;
        Id = id;
    }

    public SymbolFlags Flags { get; set; }

    public string Name { get; set; }

    public int Id { get; }

    public override int GetHashCode() => Id;

    // Instantiations share all six references. Assigning one of them still changes
    // just that symbol. The declaration list and the tables themselves stay shared.
    private class Data
    {
        internal IReadOnlyList<Node>? Declarations;
        internal Node? ValueDeclaration;
        internal Symbol? Parent;
        internal SymbolTable? Members;
        internal SymbolTable? Exports;
        internal Symbol? ExportSymbol;
        internal bool Shared;

        internal Data Copy()
        {
            var copy = (Data)MemberwiseClone();
            copy.Shared = false;
            return copy;
        }
    }

    // Almost every bound name has one declaration. Keep it in the data
    // that its instantiations share, and make a list only for a merge.
    private sealed class Declared : Data, IReadOnlyList<Node>
    {
        private readonly Node first;

        internal Declared(Node declaration)
        {
            first = declaration;
            Declarations = this;
        }

        public int Count => 1;
        public Node this[int index] => index == 0 ? first : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<Node> GetEnumerator() { yield return first; }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal void AddDeclaration(Node node)
    {
        if (data is null) data = new Declared(node);
        else if (data.Declarations is List<Node> list) list.Add(node);
        else
        {
            List<Node> merged = [.. data.Declarations ?? [], node];
            Declarations = merged;
        }
    }

    private Data? data;
    private Data Writable
    {
        get
        {
            if (data is null) data = new();
            else if (data.Shared) data = data.Copy();
            return data;
        }
    }

    protected void ShareData(Symbol source)
    {
        data = source.data;
        if (data is not null) data.Shared = true;
    }

    public IReadOnlyList<Node>? Declarations { get => data?.Declarations; set => Writable.Declarations = value; }
    public Node? ValueDeclaration { get => data?.ValueDeclaration; set => Writable.ValueDeclaration = value; }
    public Symbol? Parent { get => data?.Parent; set => Writable.Parent = value; }
    public SymbolTable? Members { get => data?.Members; set => Writable.Members = value; }
    public SymbolTable? Exports { get => data?.Exports; set => Writable.Exports = value; }
    public Symbol? ExportSymbol { get => data?.ExportSymbol; set => Writable.ExportSymbol = value; }

    public override string ToString() => $"{Name} ({Flags})";
}

// Upstream SymbolTable is a map from name to symbol. Iteration order is insertion order
// here, which keeps every report the harness writes deterministic.
internal class SymbolTable
{
    // One name fits here. For a few more a short scan costs less than
    // a dictionary with its own buckets and spare entries.
    private string? firstName;
    private Symbol? first;
    private object? rest;

    public virtual Symbol? Get(string name)
    {
        if (name == firstName) return first;
        if (rest is OrderedDictionary<string, Symbol> many) return many.GetValueOrDefault(name);
        if (rest is KeyValuePair<string, Symbol>[] few)
            foreach (var pair in few)
                if (pair.Key == name) return pair.Value;
        return null;
    }

    public virtual void Set(string name, Symbol symbol)
    {
        if (rest is OrderedDictionary<string, Symbol> many)
        {
            many[name] = symbol;
            return;
        }
        if (firstName is null || firstName == name)
        {
            firstName = name;
            first = symbol;
            return;
        }
        var few = (KeyValuePair<string, Symbol>[]?)rest ?? [];
        for (var i = 0; i < few.Length; i++)
        {
            if (few[i].Key != name) continue;
            few[i] = new(name, symbol);
            return;
        }
        if (few.Length < 7)
        {
            KeyValuePair<string, Symbol>[] grown = [.. few, new(name, symbol)];
            rest = grown;
            return;
        }
        many = new(few.Length + 2, StringComparer.Ordinal) { [firstName] = first! };
        foreach (var pair in few) many.Add(pair.Key, pair.Value);
        many.Add(name, symbol);
        rest = many;
        firstName = null;
        first = null;
    }

    public virtual int Count => rest switch
    {
        OrderedDictionary<string, Symbol> many => many.Count,
        KeyValuePair<string, Symbol>[] few => few.Length + 1,
        _ => firstName is null ? 0 : 1,
    };

    public virtual IEnumerable<KeyValuePair<string, Symbol>> All()
    {
        if (firstName is not null) yield return new(firstName, first!);
        if (rest is KeyValuePair<string, Symbol>[] few)
        {
            foreach (var pair in few) yield return pair;
        }
        else if (rest is OrderedDictionary<string, Symbol> many)
            foreach (var pair in many) yield return pair;
    }
}

internal static class InternalSymbolName
{
    public const string Prefix = "\uFDD0";   // upstream "\xFE", an invalid UTF-8 byte; here a code point that is no character. (`þ`, U+00FE, is a letter: `{ þ: "th" }`.)
    public const string Call = Prefix + "call";
    public const string Constructor = Prefix + "constructor";
    public const string New = Prefix + "new";
    public const string Index = Prefix + "index";
    public const string ExportStar = Prefix + "export";
    public const string Global = Prefix + "global";
    public const string Missing = Prefix + "missing";
    public const string Type = Prefix + "type";
    public const string Object = Prefix + "object";
    public const string JSXAttributes = Prefix + "jsxAttributes";
    public const string Class = Prefix + "class";
    public const string Function = Prefix + "function";
    public const string Computed = Prefix + "computed";
    public const string AssignmentDeclaration = Prefix + "assignment";
    public const string InstantiationExpression = Prefix + "instantiationExpression";
    public const string ImportAttributes = Prefix + "importAttributes";
    public const string ExportEquals = "export=";
    public const string Default = "default";
    public const string This = "this";
    public const string ModuleExports = "module.exports";

    // EscapeAllInternalSymbolNames replaces internal symbol name markers with "__".
    public static string EscapeAll(string name) => name.Replace(Prefix, "__", StringComparison.Ordinal);
}

internal static class SymbolTables
{
    internal static Node? FirstOrDefault(this IReadOnlyList<Node> nodes) => nodes.Count == 0 ? null : nodes[0];

    public static SymbolTable GetExports(Symbol symbol) => symbol.Exports ??= new SymbolTable();

    public static SymbolTable GetMembers(Symbol symbol) => symbol.Members ??= new SymbolTable();

    public static SymbolTable GetLocals(Node container) => container.LocalsSlot ??= new SymbolTable();
}
