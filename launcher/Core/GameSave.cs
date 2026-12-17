using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace DiRT1VR;

// One file of DiRT's save (savegame\Autosave0\<RECORD>): a 16-byte header (an additive checksum of
// the u32 words after it, then 0x185, 0x318c, 0), then chunks of [u32 bytes used: 1024, fewer in the
// last one, 0 in the spare ones][1024 bytes AES-256-ECB].
// The key is the one DiRT 2 uses. Only records whose checksum is that sum are read or written here
// (the career, the unlocks, the profile and its summary); the small link records use another sum.
internal static class SaveRecord
{
    private const int HeaderBytes = 16, PlainChunk = 1024, StoredChunk = 1028, MaxBytes = 1 << 20;
    private static readonly byte[] Key = Convert.FromHexString("BF238E52208261B11FB50901E78E45AC4660153565F09295305484E1F05166EC");

    public static byte[] Decode(byte[] bytes)
    {
        if (bytes.Length < HeaderBytes + StoredChunk || bytes.Length > MaxBytes || (bytes.Length - HeaderBytes) % StoredChunk != 0)
            throw new InvalidDataException("The save file has an unexpected length.");
        if (Read(bytes, 4) != 0x185 || Read(bytes, 8) != 0x318c)
            throw new InvalidDataException("The save file is not a DiRT 1 save.");
        if (Read(bytes, 0) != Checksum(bytes))
            throw new InvalidDataException("The save file's checksum does not match.");
        var chunks = (bytes.Length - HeaderBytes) / StoredChunk;
        var plain = new byte[chunks * PlainChunk];
        using var aes = Aes.Create();
        aes.Key = Key;
        for (var i = 0; i < chunks; i++)
        {
            var at = HeaderBytes + i * StoredChunk;
            if (Read(bytes, at) > PlainChunk) throw new InvalidDataException("The save file has an unexpected chunk.");
            aes.DecryptEcb(bytes.AsSpan(at + 4, PlainChunk), plain.AsSpan(i * PlainChunk), PaddingMode.None);
        }
        return plain;
    }

    // The same header (with a new checksum) and chunk sizes around changed contents of the same length.
    public static byte[] Encode(byte[] original, byte[] plain)
    {
        if (plain.Length == 0 || plain.Length % PlainChunk != 0 || original.Length != HeaderBytes + plain.Length / PlainChunk * StoredChunk)
            throw new InvalidDataException("The save contents have an unexpected length.");
        var chunks = plain.Length / PlainChunk;
        var bytes = new byte[HeaderBytes + chunks * StoredChunk];
        original.AsSpan(0, HeaderBytes).CopyTo(bytes);
        using var aes = Aes.Create();
        aes.Key = Key;
        for (var i = 0; i < chunks; i++)
        {
            var at = HeaderBytes + i * StoredChunk;
            original.AsSpan(at, 4).CopyTo(bytes.AsSpan(at));
            aes.EncryptEcb(plain.AsSpan(i * PlainChunk, PlainChunk), bytes.AsSpan(at + 4), PaddingMode.None);
        }
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, Checksum(bytes));
        return bytes;
    }

    public static uint Checksum(byte[] bytes)
    {
        uint sum = 0;
        for (var i = HeaderBytes; i + 4 <= bytes.Length; i += 4) sum = unchecked(sum + Read(bytes, i));
        return sum;
    }

    public static uint Read(byte[] bytes, int at) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at, 4));
}

// What the launcher reads from a save folder (one Autosave0): the player's name, DiRT's completion
// figure and which of the database's unlocks are granted.
internal sealed record SaveSummary(string Player, string Completion, IReadOnlyDictionary<int, bool> Unlocks)
{
    public int Unlocked => Unlocks.Count(u => u.Value);

    // STABGVK holds the unlocks: a count, then (unlock id, 0 or 1) pairs; DiRT's own start unlocks and
    // each championship's unlock (granted when the championship opens) are set there.
    public const string UnlockRecord = "STABGVK", SummaryRecord = "QEHGIXXYKM";

    public static SaveSummary Read(string folder)
    {
        var unlocks = ReadUnlocks(SaveRecord.Decode(File.ReadAllBytes(Path.Combine(folder, UnlockRecord))));
        string player = "", completion = "";
        try
        {
            // The summary: four u16 lengths, a u32, then the texts: "Autosave0", the title id, the
            // player's name, the completion ("0%").
            var plain = SaveRecord.Decode(File.ReadAllBytes(Path.Combine(folder, SummaryRecord)));
            var lengths = Enumerable.Range(0, 4).Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(plain.AsSpan(i * 2))).ToArray();
            var at = 12;
            var texts = new string[4];
            for (var i = 0; i < 4; i++)
            {
                if (at + lengths[i] > plain.Length) throw new InvalidDataException("The save summary is short.");
                texts[i] = Encoding.UTF8.GetString(plain, at, lengths[i]);
                at += lengths[i];
            }
            player = texts[2];
            completion = texts[3];
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { }
        return new(player, completion, unlocks);
    }

    public static Dictionary<int, bool> ReadUnlocks(byte[] plain)
    {
        var count = (int)SaveRecord.Read(plain, 0);
        if (count <= 0 || count > 1000 || 4 + count * 8 > plain.Length) throw new InvalidDataException("The save's unlock list is not readable.");
        var unlocks = new Dictionary<int, bool>();
        for (var i = 0; i < count; i++)
            unlocks[(int)SaveRecord.Read(plain, 4 + i * 8)] = SaveRecord.Read(plain, 8 + i * 8) != 0;
        return unlocks;
    }

    // Grants every unlock in the save's own list (all cars, tracks and championships DiRT knows).
    // Returns how many were newly granted.
    public static int UnlockAll(string folder)
    {
        var path = Path.Combine(folder, UnlockRecord);
        var original = File.ReadAllBytes(path);
        var plain = SaveRecord.Decode(original);
        ReadUnlocks(plain);
        var count = (int)SaveRecord.Read(plain, 0);
        var granted = 0;
        for (var i = 0; i < count; i++)
        {
            var at = 8 + i * 8;
            if (SaveRecord.Read(plain, at) != 0) continue;
            BinaryPrimitives.WriteUInt32LittleEndian(plain.AsSpan(at), 1);
            granted++;
        }
        if (granted == 0) return 0;
        var bytes = SaveRecord.Encode(original, plain);
        // Check before writing: the new file must read back as written.
        if (!SaveRecord.Decode(bytes).AsSpan().SequenceEqual(plain)) throw new InvalidDataException("The unlocked save did not read back.");
        var staged = path + ".new";
        File.WriteAllBytes(staged, bytes);
        File.Move(staged, path, true);
        return granted;
    }
}
