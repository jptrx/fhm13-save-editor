using System.Buffers.Binary;
using System.Text;

namespace Fhm.Core;

/// <summary>names.dat: the shared list of first and last names. Players and staff refer to names by index.</summary>
public sealed class NamesFile
{
    private readonly byte[] _data;
    private readonly int _recordsEnd;
    private readonly List<string> _names = [];
    private readonly List<int> _metaOffsets = [];
    private readonly List<byte[]> _added = [];
    private Dictionary<string, int>? _lookup;

    public string Path { get; }
    public int Count => _names.Count;
    public bool IsDirty => _added.Count > 0;
    public string this[int i] => i >= 0 && i < _names.Count ? _names[i] : "";

    public NamesFile(string path)
    {
        Path = path;
        _data = DatFile.ReadAllShared(path);
        int version = BinaryPrimitives.ReadInt32BigEndian(_data), count = BinaryPrimitives.ReadInt32BigEndian(_data.AsSpan(4)), o = 8;
        if (version != 0) throw new SaveFormatException($"names.dat uses format version {version}, but this editor supports version 0.");
        for (int i = 0; i < count; i++)
        {
            string s = Walker.ReadString(_data, o) ?? "";
            uint len = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(o));
            o += 4 + (len == uint.MaxValue ? 0 : (int)len);
            if (BinaryPrimitives.ReadInt32BigEndian(_data.AsSpan(o)) != i) throw new SaveFormatException($"names.dat: entry {i} is out of order.");
            _names.Add(s);
            _metaOffsets.Add(o);
            o += MetaSize;
        }
        _recordsEnd = o;
        // The rest is two sets of 102 index lists plus 204 counters; check it so we never write into a layout we misread.
        for (int i = 0; i < 204; i++) o = checked(o + 4 + 4 * BinaryPrimitives.ReadInt32BigEndian(_data.AsSpan(o)));
        if (o + 204 * 4 != _data.Length) throw new SaveFormatException("names.dat has an unexpected layout.");
    }

    private const int MetaSize = 13;   // i32 index, i32 origin, i16 use count, 3 flags

    /// <summary>Index of a name, adding it if needed. New entries copy origin and flags from <paramref name="like"/>.</summary>
    public int GetOrAdd(string name, int like)
    {
        if (_lookup is null)
        {
            _lookup = new(StringComparer.Ordinal);
            for (int i = 0; i < _names.Count; i++) _lookup.TryAdd(_names[i], i);
        }
        if (_lookup.TryGetValue(name, out int found)) return found;
        int index = _names.Count;
        var text = Encoding.BigEndianUnicode.GetBytes(name);
        var b = new byte[4 + text.Length + MetaSize];
        BinaryPrimitives.WriteInt32BigEndian(b, text.Length);
        text.CopyTo(b, 4);
        var meta = b.AsSpan(4 + text.Length);
        if (like >= 0 && like < _metaOffsets.Count) _data.AsSpan(_metaOffsets[like], MetaSize).CopyTo(meta);
        BinaryPrimitives.WriteInt32BigEndian(meta, index);
        BinaryPrimitives.WriteInt16BigEndian(meta[8..], 1);
        _added.Add(b);
        _names.Add(name);
        _lookup[name] = index;
        return index;
    }

    public void WriteTo(Stream s)
    {
        var header = _data[..8];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), _names.Count);
        s.Write(header);
        s.Write(_data, 8, _recordsEnd - 8);
        foreach (var b in _added) s.Write(b);
        s.Write(_data, _recordsEnd, _data.Length - _recordsEnd);
    }
}
