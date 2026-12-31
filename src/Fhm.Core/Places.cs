using System.Buffers.Binary;

namespace Fhm.Core;

/// <summary>The cities people can be born in. The game keeps a person's city as its number in cities.dat; the state and the country follow from the city.</summary>
public sealed class Places
{
    public readonly record struct City(string Name, string State, int Nation, int People) { public int Number { get; init; } public int StateNumber { get; init; } }
    /// <summary>A state, province or region. The number is its own, not its place in the list.</summary>
    public readonly record struct State(int Number, string Name, int Nation);

    private readonly City[] _cities;
    private readonly Dictionary<int, int> _byNumber = [];
    /// <summary>The states that have a name.</summary>
    public IReadOnlyList<State> States { get; }
    private readonly string[] _nations;
    public IReadOnlyList<City> Cities => _cities;

    internal Places(byte[] cities, byte[] states, string[] nations)
    {
        _nations = nations;
        // State: number, nation, name, abbreviation, people, unused, list of numbers.
        var of = Read(states, "states.dat", 2, (d, at) =>
        {
            int nation = I32(d, at + 4), o = at + 8;
            string name = Text(d, ref o); Text(d, ref o);
            o += 8;
            return (new State(I32(d, at), name, nation), checked(o + 4 + 4 * I32(d, o)));
        });
        // City: number, state, name, abbreviation, people, latitude, longitude, hidden.
        _cities = Read(cities, "cities.dat", 1, (d, at) =>
        {
            int state = I32(d, at + 4), o = at + 8;
            string name = Text(d, ref o); Text(d, ref o);
            var s = state >= 0 && state < of.Length ? of[state] : new State(-1, "", -1);
            return (new City(name, s.Name, s.Nation, I32(d, o)) { Number = I32(d, at), StateNumber = s.Number }, o + 21);
        });
        States = [.. of.Where(s => s.Name != "")];
        for (int i = 0; i < _cities.Length; i++) _byNumber.TryAdd(_cities[i].Number, i);
    }

    /// <summary>The place in the list of the city with this number of its own, or -1. Arenas use that number; people and teams use the place in the list.</summary>
    public int Find(int number) => _byNumber.GetValueOrDefault(number, -1);
    public string Name(int city) => city >= 0 && city < _cities.Length ? Name(_cities[city]) : "";
    public string Name(City c) => string.Join(", ", new[] { c.Name, Region(c) }.Where(s => s != ""));
    /// <summary>The state and the country.</summary>
    public string Region(City c)
    {
        string nation = c.Nation >= 0 && c.Nation < _nations.Length ? _nations[c.Nation] : "";
        return string.Join(", ", new[] { c.State == c.Name || c.State == nation ? "" : c.State, nation }.Where(s => s != ""));
    }

    private static int I32(byte[] d, int o) => BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o));
    private static string Text(byte[] d, ref int o)
    {
        string s = Walker.ReadString(d, o) ?? "";
        o += 4 + Math.Max(0, I32(d, o));
        return s;
    }

    private static T[] Read<T>(byte[] d, string file, int version, Func<byte[], int, (T, int)> one)
    {
        try
        {
            if (I32(d, 0) != version) throw new SaveFormatException($"{file} uses format version {I32(d, 0)}, but this editor supports version {version}.");
            int n = I32(d, 4), o = 8;
            if (n < 0 || n > d.Length) throw new SaveFormatException($"{file} has an invalid record count.");
            var all = new T[n];
            for (int i = 0; i < n; i++) (all[i], o) = one(d, o);
            return o == d.Length ? all : throw new SaveFormatException($"{file} has an unexpected layout.");
        }
        catch (Exception e) when (e is ArgumentException or OverflowException or IndexOutOfRangeException) { throw new SaveFormatException($"{file} has an unexpected layout."); }
    }
}
