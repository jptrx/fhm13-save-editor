using System.Text.Json;

namespace Fhm.Core;

public enum NodeKind { I32, U16, I16, U8, I8, Bool, F64, I64, Color, Str, List, Fixed, Struct, Opt }

/// <summary>One field in a record layout. Names are the field's offset (hex) in the game's own object.</summary>
public sealed class Node
{
    public required string Name { get; init; }
    public required NodeKind Kind { get; init; }
    public int Count { get; init; }
    public Node[] Children { get; init; } = [];
    /// <summary>Byte size when it never varies, otherwise -1.</summary>
    public int Size { get; private set; }

    internal void ComputeSize() => Size = Kind switch
    {
        NodeKind.I32 => 4,
        NodeKind.U16 or NodeKind.I16 => 2,
        NodeKind.U8 or NodeKind.I8 or NodeKind.Bool => 1,
        NodeKind.F64 or NodeKind.I64 => 8,
        NodeKind.Color => 11,
        NodeKind.Struct => SumChildren(),
        NodeKind.Fixed => SumChildren() is var s && s < 0 ? -1 : s * Count,
        _ => -1,
    };

    /// <summary>Total size of one set of children, or -1 if it varies.</summary>
    public int ChildSize { get; private set; }
    private int SumChildren()
    {
        int t = 0;
        foreach (var c in Children) { if (c.Size < 0) return -1; t += c.Size; }
        return t;
    }
    internal void ComputeChildSize() => ChildSize = SumChildren();
}

public sealed class FileSchema
{
    public required string FileName { get; init; }
    public required int Version { get; init; }
    public required Node[] Fields { get; init; }
    /// <summary>More data, which this editor doesn't read, follows the records; it's kept as it is.</summary>
    public bool HasTail { get; init; }

    private static readonly Lazy<Dictionary<string, FileSchema>> All = new(Load);
    public static FileSchema For(string name) => All.Value[name];
    /// <summary>The same layout in another file.</summary>
    public FileSchema In(string name) => new() { FileName = name + ".dat", Version = Version, Fields = Fields, HasTail = HasTail };

    private static Dictionary<string, FileSchema> Load()
    {
        using var s = typeof(FileSchema).Assembly.GetManifestResourceStream("schema.json")!;
        using var doc = JsonDocument.Parse(s);
        return doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => new FileSchema
        {
            FileName = p.Name + ".dat",
            Version = p.Value.GetProperty("version").GetInt32(),
            Fields = ParseNodes(p.Value.GetProperty("record")),
            HasTail = p.Value.TryGetProperty("tail", out _),
        });
    }

    private static Node[] ParseNodes(JsonElement e) => [.. e.EnumerateArray().Select(ParseNode)];

    private static Node ParseNode(JsonElement e)
    {
        string kind = e[0].GetString()!, name = e[1].GetString()!;
        var node = kind switch
        {
            "list" => new Node { Name = name, Kind = NodeKind.List, Children = ParseNodes(e[2]) },
            "struct" => new Node { Name = name, Kind = NodeKind.Struct, Children = ParseNodes(e[2]) },
            "opt" => new Node { Name = name, Kind = NodeKind.Opt, Children = ParseNodes(e[2]) },
            "fixed" => new Node { Name = name, Kind = NodeKind.Fixed, Count = e[2].GetInt32(), Children = ParseNodes(e[3]) },
            "f32" => new Node { Name = name, Kind = NodeKind.F64 },   // QDataStream writes floats as doubles
            "date" => new Node { Name = name, Kind = NodeKind.I64 },
            _ => new Node { Name = name, Kind = Enum.Parse<NodeKind>(kind, ignoreCase: true) },
        };
        node.ComputeChildSize();
        node.ComputeSize();
        return node;
    }
}
