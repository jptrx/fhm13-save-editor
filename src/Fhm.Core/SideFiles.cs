using System.Buffers.Binary;

namespace Fhm.Core;

/// <summary>
/// Files that have to grow along when players or staff are created: every player has an entry in line_chemistry.dat and scouting.dat,
/// and world.dat holds the next free id for players and for staff.
/// </summary>
internal sealed class SideFiles
{
    private const int LinemateSize = 6;   // flag, player, value
    private readonly byte[] _chemistry, _scouting, _world;
    private readonly int _chemistryAt, _playerIdAt;

    public int NextPlayerId { get; }
    public int NextStaffId { get; }

    public SideFiles(Func<string, byte[]> read, int players, int highestPlayerId, int highestStaffId)
    {
        (_chemistry, _scouting, _world) = (read("line_chemistry.dat"), read("scouting.dat"), read("world.dat"));
        if (I32(_chemistry, 4) != players || I32(_scouting, 4) != players) throw new SaveFormatException("The player lists of this league don't match each other.");
        _chemistryAt = EndOfPlayers(_chemistry, 8, players);
        // Retired players follow, with their own count.
        if (EndOfPlayers(_chemistry, _chemistryAt + 4, I32(_chemistry, _chemistryAt)) != _chemistry.Length) throw new SaveFormatException("line_chemistry.dat has an unexpected layout.");
        NextStaffId = I32(_world, _world.Length - 4);
        _playerIdAt = FindPlayerId(_world, highestPlayerId);
        NextPlayerId = I32(_world, _playerIdAt);
        if (NextStaffId <= highestStaffId) throw new SaveFormatException("world.dat: the next staff id could not be read.");
    }

    private static int I32(byte[] d, int o) => BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o));

    private static int EndOfPlayers(byte[] d, int o, int count)
    {
        for (; count > 0; count--) o = checked(o + 4 + LinemateSize * I32(d, o));
        return o;
    }

    /// <summary>
    /// The id is followed by a decimal number, two lists of numbers, a list of (number, short, text), a list of (text, three numbers) and two more numbers.
    /// Only one place in the file fits that and ends exactly at the end of the file.
    /// </summary>
    private static int FindPlayerId(byte[] d, int highest)
    {
        for (int at = d.Length - 40; at >= 8; at--)
        {
            int id = I32(d, at);
            if (id <= highest || id > highest + 1_000_000) continue;
            int o = at + 12;
            try
            {
                for (int l = 0; l < 2; l++) o += 4 + 4 * Count(o);
                int n = Count(o); o += 4;
                for (; n > 0; n--) o = Text(o + 6);
                n = Count(o); o += 4;
                for (; n > 0; n--) o = Text(o) + 12;
                if (o + 8 == d.Length) return at;
            }
            catch (ArgumentException) { }
        }
        throw new SaveFormatException("world.dat: the next player id could not be read.");

        int Count(int o) => I32(d, o) is >= 0 and < 100_000 and var n ? n : throw new ArgumentException("not a list");
        int Text(int o) => o + 4 + (I32(d, o) is var n && n == -1 ? 0 : n is >= 0 and < 10_000 ? n : throw new ArgumentException("not a text"));
    }

    public IEnumerable<(string File, Action<Stream> Write)> Pending(int newPlayers, int newStaff)
    {
        if (newPlayers > 0)
        {
            yield return ("line_chemistry.dat", s =>
            {
                WriteHeader(s, _chemistry, newPlayers);
                s.Write(_chemistry, 8, _chemistryAt - 8);
                for (int i = 0; i < newPlayers; i++)
                {
                    s.Write([0, 0, 0, 10]);
                    for (int m = 0; m < 10; m++) s.Write([0, 0xff, 0xff, 0xff, 0xff, 0]);
                }
                s.Write(_chemistry, _chemistryAt, _chemistry.Length - _chemistryAt);
            });
            yield return ("scouting.dat", s => { WriteHeader(s, _scouting, newPlayers); s.Write(_scouting, 8, _scouting.Length - 8); s.Write(new byte[4 * newPlayers]); });
        }
        if (newPlayers + newStaff > 0)
            yield return ("world.dat", s =>
            {
                byte[] d = [.. _world];
                BinaryPrimitives.WriteInt32BigEndian(d.AsSpan(_playerIdAt), NextPlayerId + newPlayers);
                BinaryPrimitives.WriteInt32BigEndian(d.AsSpan(d.Length - 4), NextStaffId + newStaff);
                s.Write(d);
            });
    }

    private static void WriteHeader(Stream s, byte[] d, int more)
    {
        var h = d[..8];
        BinaryPrimitives.WriteInt32BigEndian(h.AsSpan(4), I32(d, 4) + more);
        s.Write(h);
    }
}
