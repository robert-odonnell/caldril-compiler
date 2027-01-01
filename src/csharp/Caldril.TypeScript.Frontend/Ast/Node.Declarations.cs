using System.Numerics;

namespace Caldril.TypeScript.Frontend.Ast;

// The driver embeds the parser's output for its fixed declarations.
// Only the build writes it. No project or external file is read as a tree.
internal partial class Node
{
    internal static void WriteDeclarations(BinaryWriter output, SourceFile file)
    {
        if (!file.IsDeclarationFile || file.IsBound || file.Refused != null || !file.Sloppy.IsEmpty ||
            file.ImportTypes.Count != 0 || file.HasSkippedOperands)
            throw new InvalidDataException($"Unexpected declaration file {file.FileName}.");

        List<Node> nodes = [file];
        Dictionary<Node, int> ids = new() { [file] = 0 };
        for (var i = 0; i < nodes.Count; ++i)
            foreach (var child in nodes[i].Children)
                if (ids.TryAdd(child, nodes.Count)) nodes.Add(child);

        output.Write(nodes.Count);
        output.Write((int)file.Format);
        output.Write(file.EndOfFileToken == null ? -1 : ids[file.EndOfFileToken]);
        output.Write(file.ExternalModuleIndicator == null ? -1 : ids[file.ExternalModuleIndicator]);
        foreach (var node in nodes)
        {
            output.Write((ushort)node.Kind);
            output.Write(node.Pos);
            output.Write(node.End);
        }
        foreach (var node in nodes)
        {
            if (node.extra != 0 || node.content is Layout)
                throw new InvalidDataException($"Unexpected bound slot in {file.FileName}.");
            output.Write((uint)node.Flags);
            output.Write((byte)node.details);
            output.Write(node.modifiers);
            output.Write((ushort)node.OperatorKind);
            output.Write(node.maskOrStart);
            if (node.content is string text)
            {
                output.Write(-1);
                output.Write(text);
            }
            else
            {
                output.Write(node.Children.Count);
                foreach (var child in node.Children)
                {
                    if (child.Parent != node) throw new InvalidDataException("Unexpected declaration parent.");
                    output.Write(ids[child]);
                }
            }
            for (int i = 0; i < BitOperations.PopCount(node.maskOrStart); ++i)
            {
                var slot = node.slots is object?[] many ? many[i] : node.slots;
                if (slot is Node field) output.Write(ids[field]);
                else if (slot is List<string> pieces)
                {
                    output.Write(~pieces.Count);
                    output.Write((byte)3);
                    foreach (var piece in pieces) output.Write(piece);
                }
                else if (slot is List<Node> list)
                {
                    output.Write(~list.Count);
                    switch (list)
                    {
                        case TypeArgumentList args:
                            output.Write((byte)1);
                            output.Write(args.Start);
                            output.Write(args.End);
                            output.Write(args.TrailingComma ?? -1);
                            break;
                        case TypeParameterList parameters:
                            output.Write((byte)2);
                            output.Write(parameters.Start);
                            output.Write(parameters.End);
                            break;
                        default:
                            output.Write((byte)0);
                            break;
                    }
                    foreach (var item in list) output.Write(ids[item]);
                }
                else throw new InvalidDataException($"Unexpected declaration slot in {file.FileName}.");
            }
        }
    }

    internal static SourceFile ReadDeclarations(BinaryReader input, TypeScriptSourceFile source)
    {
        var nodes = new Node[input.ReadInt32()];
        var file = new SourceFile(source.Path, source.Text) { IsDeclarationFile = true, Format = (JavaScriptFormat)input.ReadInt32() };
        int eof = input.ReadInt32();
        int indicator = input.ReadInt32();
        for (int i = 0; i < nodes.Length; ++i)
        {
            var kind = (Kind)input.ReadUInt16();
            int start = input.ReadInt32(), end = input.ReadInt32();
            nodes[i] = i == 0 ? file : new Node(kind, start, end);
        }
        if (eof >= 0) file.EndOfFileToken = nodes[eof];
        if (indicator >= 0) file.ExternalModuleIndicator = nodes[indicator];
        foreach (var node in nodes)
        {
            node.Flags = (NodeFlags)input.ReadUInt32();
            node.details = (Detail)input.ReadByte();
            node.modifiers = input.ReadUInt16();
            node.OperatorKind = (Kind)input.ReadUInt16();
            node.maskOrStart = input.ReadUInt64();
            int count = input.ReadInt32();
            if (count < 0) node.content = input.ReadString();
            else if (count != 0)
            {
                var children = new Node[count];
                for (var i = 0; i < count; ++i)
                {
                    var child = children[i] = nodes[input.ReadInt32()];
                    child.Parent = node;
                }
                node.content = count == 1 ? children[0] : children;
            }
            int size = BitOperations.PopCount(node.maskOrStart);
            if (size == 1) node.slots = ReadSlot();
            else if (size > 1)
            {
                var slots = new object[size];
                for (var i = 0; i < size; ++i) slots[i] = ReadSlot();
                node.slots = slots;
            }
        }
        return file;

        object ReadSlot()
        {
            int id = input.ReadInt32();
            if (id >= 0) return nodes[id];
            int count = ~id;
            var kind = input.ReadByte();
            if (kind == 3)
            {
                List<string> pieces = new(count);
                for (int i = 0; i < count; ++i) pieces.Add(input.ReadString());
                return pieces;
            }
            List<Node> list = kind switch
            {
                1 => new TypeArgumentList(input.ReadInt32(), input.ReadInt32(), input.ReadInt32() is var comma && comma >= 0 ? comma : null),
                2 => new TypeParameterList(input.ReadInt32(), input.ReadInt32()),
                _ => new List<Node>(count),
            };
            for (int i = 0; i < count; ++i) list.Add(nodes[input.ReadInt32()]);
            return list;
        }
    }
}
