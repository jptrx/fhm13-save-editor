using System.Buffers.Binary;
using System.Text;

namespace Fhm.Core;

/// <summary>A field in a record: where it is, and (decoded when first asked for) its children for lists and structs.</summary>
public sealed class Val(Node node, int offset, byte[] data)
{
    private Group[]? _items;
    public Node Node => node;
    public int Offset => offset;
    public Group[] Items => _items ??= ReadItems();

    private Group[] ReadItems()
    {
        int o = offset, count;
        switch (node.Kind)
        {
            case NodeKind.List: count = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(o)); o += 4; break;
            case NodeKind.Fixed: count = node.Count; break;
            case NodeKind.Struct: count = 1; break;
            case NodeKind.Opt: count = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(o)) == -1 ? 0 : 1; o += 4; break;
            default: return [];
        }
        var items = new Group[count];
        for (int i = 0; i < count; i++) items[i] = new Group(node.Children, data, ref o);
        return items;
    }
}

public sealed class Group
{
    private readonly Node[] _nodes;
    private readonly Val[] _vals;

    public int Offset { get; }
    public int End { get; }

    internal Group(Node[] nodes, byte[] data, ref int o)
    {
        Offset = o;
        _nodes = nodes;
        _vals = new Val[nodes.Length];
        for (int i = 0; i < nodes.Length; i++) { _vals[i] = new Val(nodes[i], o, data); o = Walker.Skip(data, o, nodes[i]); }
        End = o;
    }

    public Val this[string name]
    {
        get
        {
            int i = Array.FindIndex(_nodes, n => n.Name == name);
            return i >= 0 ? _vals[i] : throw new KeyNotFoundException($"Field '{name}' not found.");
        }
    }
    public IEnumerable<Val> Values => _vals;
}

/// <summary>
/// One editable record. Numbers are patched in place. Text and list items are spliced and the record is re-read,
/// so any <see cref="Val"/> or <see cref="Group"/> taken before that is out of date afterwards.
/// </summary>
public sealed class Record
{
    private readonly Node[] _fields;
    public byte[] Data { get; private set; }
    public Group Root { get; private set; } = null!;

    public Record(byte[] data, FileSchema schema) : this(data, schema.Fields) { }
    private Record(byte[] data, Node[] fields) { (Data, _fields) = (data, fields); Parse(); }

    private void Parse()
    {
        int o = 0;
        Root = new Group(_fields, Data, ref o);
        if (o != Data.Length) throw new SaveFormatException("Record length does not match its layout.");
    }

    public double Number(string field) => Number(Root[field]);
    public double Number(Val v)
    {
        var s = Data.AsSpan(v.Offset);
        return v.Node.Kind switch
        {
            NodeKind.I32 => BinaryPrimitives.ReadInt32BigEndian(s),
            NodeKind.U16 => BinaryPrimitives.ReadUInt16BigEndian(s),
            NodeKind.I16 => BinaryPrimitives.ReadInt16BigEndian(s),
            NodeKind.U8 or NodeKind.Bool => s[0],
            NodeKind.I8 => (sbyte)s[0],
            NodeKind.F64 => BinaryPrimitives.ReadDoubleBigEndian(s),
            NodeKind.I64 => BinaryPrimitives.ReadInt64BigEndian(s),
            _ => throw new InvalidOperationException($"'{v.Node.Name}' is not a number."),
        };
    }
    public int Int(string field) => (int)Number(field);
    public int Int(Val v) => (int)Number(v);
    public bool Flag(string field) => Number(field) != 0;

    public void Set(string field, double value) => Set(Root[field], value);
    public void Set(Val v, double value)
    {
        var s = Data.AsSpan(v.Offset);
        switch (v.Node.Kind)
        {
            case NodeKind.I32: BinaryPrimitives.WriteInt32BigEndian(s, checked((int)value)); break;
            case NodeKind.U16: BinaryPrimitives.WriteUInt16BigEndian(s, checked((ushort)value)); break;
            case NodeKind.I16: BinaryPrimitives.WriteInt16BigEndian(s, checked((short)value)); break;
            case NodeKind.U8: s[0] = checked((byte)value); break;
            case NodeKind.I8: s[0] = (byte)checked((sbyte)value); break;
            case NodeKind.Bool: s[0] = value != 0 ? (byte)1 : (byte)0; break;
            case NodeKind.F64: BinaryPrimitives.WriteDoubleBigEndian(s, value); break;
            case NodeKind.I64: BinaryPrimitives.WriteInt64BigEndian(s, (long)value); break;
            default: throw new InvalidOperationException($"'{v.Node.Name}' cannot be set as a number.");
        }
    }

    public string? Text(string field) => Walker.ReadString(Data, Root[field].Offset);
    public void SetText(string field, string value) => SetText(Root[field], value);
    public void SetText(Val v, string value)
    {
        int o = v.Node.Kind == NodeKind.Str ? v.Offset : throw new InvalidOperationException($"'{v.Node.Name}' is not a text.");
        uint oldLen = BinaryPrimitives.ReadUInt32BigEndian(Data.AsSpan(o));
        int oldEnd = o + 4 + (oldLen == uint.MaxValue ? 0 : (int)oldLen);
        var text = Encoding.BigEndianUnicode.GetBytes(value);
        var b = new byte[4 + text.Length];
        BinaryPrimitives.WriteInt32BigEndian(b, text.Length);
        text.CopyTo(b, 4);
        Splice(o, oldEnd, b);
    }

    /// <summary>A colour, as the game's toolkit stores it: a kind (1 = red, green and blue), then 16 bits each for opacity, red, green, blue and padding.</summary>
    public (byte R, byte G, byte B) Color(string field) => Data.AsSpan(Kind(field, NodeKind.Color), 11) is var c ? (c[3], c[5], c[7]) : default;
    public void SetColor(string field, (byte R, byte G, byte B) c) =>
        new byte[] { 1, 0xff, 0xff, c.R, c.R, c.G, c.G, c.B, c.B, 0, 0 }.CopyTo(Data.AsSpan(Kind(field, NodeKind.Color)));
    private int Kind(string field, NodeKind kind) => Root[field] is var v && v.Node.Kind == kind ? v.Offset : throw new InvalidOperationException($"'{field}' is not a {kind}.");

    /// <summary>A blank item for a list (all zero, empty lists), to fill in and pass to <see cref="Add"/>.</summary>
    public static Record NewItem(Val list) => new(Walker.Blank(list.Node.Children), list.Node.Children);

    public void Add(Val list, Record item)
    {
        int count = Count(list), end = list.Items.Length == 0 ? list.Offset + 4 : list.Items[^1].End;
        BinaryPrimitives.WriteInt32BigEndian(Data.AsSpan(list.Offset), count + 1);
        Splice(end, end, item.Data);
    }

    public void Remove(Val list, int index)
    {
        int count = Count(list);
        var item = list.Items[index];
        BinaryPrimitives.WriteInt32BigEndian(Data.AsSpan(list.Offset), count - 1);
        Splice(item.Offset, item.End, []);
    }

    /// <summary>The bytes of a list's items, to rearrange and pass to <see cref="SetItems"/>.</summary>
    public List<byte[]> ItemBytes(Val list) => [.. list.Items.Select(i => Data[i.Offset..i.End])];
    public void SetItems(Val list, IReadOnlyList<byte[]> items)
    {
        int end = list.Items.Length == 0 ? list.Offset + 4 : list.Items[^1].End;
        _ = Count(list);
        BinaryPrimitives.WriteInt32BigEndian(Data.AsSpan(list.Offset), items.Count);
        Splice(list.Offset + 4, end, [.. items.SelectMany(b => b)]);
    }

    private int Count(Val list) => list.Node.Kind == NodeKind.List ? BinaryPrimitives.ReadInt32BigEndian(Data.AsSpan(list.Offset))
        : throw new InvalidOperationException($"'{list.Node.Name}' is not a list.");

    /// <summary>Goes back to an earlier <see cref="Data"/>.</summary>
    internal void Restore(byte[] data) { Data = data; Parse(); }

    private void Splice(int from, int to, ReadOnlySpan<byte> with)
    {
        Data = [.. Data.AsSpan(0, from), .. with, .. Data.AsSpan(to)];
        Parse();
    }
}
