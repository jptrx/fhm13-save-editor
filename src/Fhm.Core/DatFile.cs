using System.Buffers.Binary;
using System.Text;

namespace Fhm.Core;

public class SaveFormatException(string message) : Exception(message);

/// <summary>
/// A game .dat file: i32 version, i32 count, then variable-length records (big-endian Qt data stream).
/// Records stay as raw bytes, so anything that is not edited is written back exactly as it was read.
/// </summary>
public sealed class DatFile
{
    private const int HeaderSize = 8;
    private readonly byte[] _data;
    private readonly int[] _offsets;                 // Count + 1 entries
    private readonly Dictionary<int, byte[]> _edited = [];
    private readonly List<byte[]> _added = [];       // new records, as they were created

    public FileSchema Schema { get; }
    public string Path { get; }
    /// <summary>Records in the file on disk; new ones come after these.</summary>
    public int SavedCount => _offsets.Length - 1;
    public int AddedCount => _added.Count;
    public int Count => SavedCount + _added.Count;
    public bool IsDirty => _edited.Count > 0 || _added.Count > 0;
    public int EditedCount => _edited.Keys.Count(i => i < SavedCount) + _added.Count;
    /// <summary>Raised with the record's index after anything about it changed.</summary>
    public event Action<int>? Changed;

    private DatFile(string path, FileSchema schema, byte[] data, int[] offsets)
        => (Path, Schema, _data, _offsets) = (path, schema, data, offsets);

    public static DatFile Load(string path, FileSchema schema)
    {
        var data = ReadAllShared(path);
        string file = System.IO.Path.GetFileName(path);
        if (data.Length < HeaderSize) throw new SaveFormatException($"{file} is too short to be a save file.");
        int version = BinaryPrimitives.ReadInt32BigEndian(data), count = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(4));
        if (version != schema.Version)
            throw new SaveFormatException($"{file} uses format version {version}, but this editor supports version {schema.Version}. " +
                (version < schema.Version ? "Load the league in the game and save it once, then try again." : "The game has been updated; the editor needs an update too."));
        if (count < 0 || count > data.Length) throw new SaveFormatException($"{file} has an invalid record count.");
        var offsets = new int[count + 1];
        int o = HeaderSize;
        for (int i = 0; i < count; i++)
        {
            offsets[i] = o;
            try { o = Walker.Skip(data, o, schema.Fields); }
            catch (Exception e) when (e is SaveFormatException or IndexOutOfRangeException or ArgumentOutOfRangeException)
            { throw new SaveFormatException($"{file}: record {i} could not be read ({e.Message})."); }
        }
        offsets[count] = o;
        if (o != data.Length && !schema.HasTail) throw new SaveFormatException($"{file}: {data.Length - o} unexpected bytes after the last record.");
        return new DatFile(path, schema, data, offsets);
    }

    /// <summary>Reads a file the game may have open.</summary>
    internal static byte[] ReadAllShared(string path)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var b = new byte[f.Length];
        f.ReadExactly(b);
        return b;
    }

    public ReadOnlySpan<byte> Raw(int i) => _edited.TryGetValue(i, out var b) ? b : Original(i);
    /// <summary>The record as it is on disk, or as it was created when it's new.</summary>
    public ReadOnlySpan<byte> Original(int i) => i < SavedCount ? _data.AsSpan(_offsets[i], _offsets[i + 1] - _offsets[i]) : _added[i - SavedCount];
    public bool IsEdited(int i) => i >= SavedCount || _edited.ContainsKey(i);
    public Record Get(int i) => new(Raw(i).ToArray(), Schema);

    public void Put(int i, Record r)
    {
        if (Walker.Skip(r.Data, 0, Schema.Fields) != r.Data.Length) throw new SaveFormatException("Edited record is not valid.");
        if (r.Data.AsSpan().SequenceEqual(Original(i))) _edited.Remove(i);
        else _edited[i] = [.. r.Data];
        Changed?.Invoke(i);
    }

    public void Revert(int i) { _edited.Remove(i); Changed?.Invoke(i); }
    public IReadOnlyList<int> EditedIndexes => [.. _edited.Keys.Union(Enumerable.Range(SavedCount, _added.Count)).Order()];

    public int Add(Record r)
    {
        if (Walker.Skip(r.Data, 0, Schema.Fields) != r.Data.Length) throw new SaveFormatException("New record is not valid.");
        _added.Add([.. r.Data]);
        Changed?.Invoke(Count - 1);
        return Count - 1;
    }

    /// <summary>Takes back the newest added record. Only the last one can go, because records are known by their place in the file.</summary>
    public void RemoveLastAdded()
    {
        if (_added.Count == 0) throw new InvalidOperationException("There is no new record to remove.");
        int i = Count - 1;
        _edited.Remove(i);
        _added.RemoveAt(_added.Count - 1);
        Changed?.Invoke(i);
    }

    /// <summary>Finds the byte offset of the named top-level fields inside record i.</summary>
    public void Locate(int i, int[] slotOfField, Span<int> result) => Walker.Locate(Raw(i), Schema.Fields, slotOfField, result);

    /// <summary>Maps field names to slots for <see cref="Locate"/>.</summary>
    public int[] Slots(params string[] names)
    {
        var map = new int[Schema.Fields.Length];
        Array.Fill(map, -1);
        for (int s = 0; s < names.Length; s++)
        {
            int f = Array.FindIndex(Schema.Fields, n => n.Name == names[s]);
            if (f < 0) throw new ArgumentException($"No field '{names[s]}' in {Schema.FileName}.");
            map[f] = s;
        }
        return map;
    }

    public void WriteTo(Stream s)
    {
        var header = _data[..HeaderSize];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Count);
        s.Write(header);
        int from = HeaderSize;
        foreach (var (i, bytes) in _edited.Where(e => e.Key < SavedCount).OrderBy(e => e.Key))
        {
            s.Write(_data, from, _offsets[i] - from);
            s.Write(bytes);
            from = _offsets[i + 1];
        }
        s.Write(_data, from, _data.Length - from);
        for (int i = SavedCount; i < Count; i++) s.Write(Raw(i));
    }
}

internal static class Walker
{
    public static int Skip(ReadOnlySpan<byte> d, int o, Node[] nodes)
    {
        foreach (var n in nodes) o = Skip(d, o, n);
        if (o > d.Length) throw new SaveFormatException("ran past the end of the data");
        return o;
    }

    public static int Skip(ReadOnlySpan<byte> d, int o, Node n)
    {
        if (n.Size >= 0) return o + n.Size;
        switch (n.Kind)
        {
            case NodeKind.Str:
                uint len = BinaryPrimitives.ReadUInt32BigEndian(d[o..]);
                if (len == uint.MaxValue) return o + 4;
                if ((len & 1) != 0 || len > d.Length - o) throw new SaveFormatException("invalid text length");
                return o + 4 + (int)len;
            case NodeKind.List:
                int count = BinaryPrimitives.ReadInt32BigEndian(d[o..]);
                o += 4;
                if (count < 0 || count > d.Length - o) throw new SaveFormatException("invalid list length");
                if (n.ChildSize >= 0) return checked(o + count * n.ChildSize);
                for (int i = 0; i < count; i++) o = Skip(d, o, n.Children);
                return o;
            case NodeKind.Fixed:
                for (int i = 0; i < n.Count; i++) o = Skip(d, o, n.Children);
                return o;
            case NodeKind.Struct:
                return Skip(d, o, n.Children);
            case NodeKind.Opt:
                return BinaryPrimitives.ReadInt32BigEndian(d[o..]) == -1 ? o + 4 : Skip(d, o + 4, n.Children);
            default: throw new InvalidOperationException();
        }
    }

    /// <summary>The bytes of a record whose numbers are zero and whose lists, texts and optional parts are empty.</summary>
    public static byte[] Blank(Node[] nodes) => [.. nodes.SelectMany(n => n.Kind switch
    {
        NodeKind.Opt => [0xff, 0xff, 0xff, 0xff],
        NodeKind.Struct => Blank(n.Children),
        NodeKind.Fixed => Enumerable.Repeat(Blank(n.Children), n.Count).SelectMany(b => b),
        NodeKind.Str or NodeKind.List => new byte[4],
        _ => new byte[n.Size],
    })];

    public static void Locate(ReadOnlySpan<byte> d, Node[] fields, int[] slotOf, Span<int> result)
    {
        int o = 0;
        for (int f = 0; f < fields.Length; f++)
        {
            if (slotOf[f] >= 0) result[slotOf[f]] = o;
            o = Skip(d, o, fields[f]);
        }
    }

    public static string? ReadString(ReadOnlySpan<byte> d, int o)
    {
        uint len = BinaryPrimitives.ReadUInt32BigEndian(d[o..]);
        return len == uint.MaxValue ? null : Encoding.BigEndianUnicode.GetString(d.Slice(o + 4, (int)len));
    }
}
