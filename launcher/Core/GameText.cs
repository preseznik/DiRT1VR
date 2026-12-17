using System.Buffers.Binary;
using System.Text;

namespace DiRT1VR;

// DiRT's own English texts (language\languagedata_english.lng), so the launcher can show a list
// entry the way the game names it: "cmr6db_Otay_Valley_1" is "San Ysidro Mountains".
// The file (big-endian): "LNGT" size, then sections of a 4-character tag and a size: HSHS/HSHT (a
// hash table, not needed here), SIDA (a count, not in its size, then that many pairs of offsets:
// the id in SIDB, the text in LNGB), SIDB (the ids, 0-terminated), LNGB (the texts, UTF-8).
internal static class GameText
{
    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyDictionary<string, string> For(string? game)
    {
        if (string.IsNullOrWhiteSpace(game)) return new Dictionary<string, string>();
        game = game.Trim();
        lock (Cache)
        {
            if (Cache.TryGetValue(game, out var known)) return known;
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var name in new[] { "languagedata_english.lng", "languagedata_us.lng" })
            {
                try
                {
                    texts = Read(File.ReadAllBytes(Path.Combine(game, "language", name)));
                    if (texts.Count > 0) break;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
            }
            Cache[game] = texts;
            return texts;
        }
    }

    public static Dictionary<string, string> Read(byte[] data)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        if (data.Length < 8 || Encoding.ASCII.GetString(data, 0, 4) != "LNGT") return texts;
        int sida = -1, sidb = -1, lngb = -1;
        for (var at = 8; at + 8 <= data.Length;)
        {
            var tag = Encoding.ASCII.GetString(data, at, 4);
            var size = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at + 4));
            if (size < 0 || at + 8 + size > data.Length) break;
            switch (tag)
            {
                case "SIDA": sida = at + 8; break;
                case "SIDB": sidb = at + 8; break;
                case "LNGB": lngb = at + 8; break;
            }
            // SIDA's size leaves out its count.
            at += 8 + size + (tag == "SIDA" ? 4 : 0);
        }
        if (sida < 0 || sidb < 0 || lngb < 0) return texts;
        var count = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(sida));
        for (var i = 0; i < count && sida + 4 + 8 * i + 8 <= data.Length; i++)
        {
            var id = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(sida + 4 + 8 * i));
            var text = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(sida + 8 + 8 * i));
            var key = Text(data, sidb + (long)id);
            if (key.Length > 0) texts[key] = Text(data, lngb + (long)text);
        }
        return texts;
    }

    private static string Text(byte[] data, long at)
    {
        if (at < 0 || at >= data.Length) return "";
        var end = Array.IndexOf(data, (byte)0, (int)at);
        if (end < 0) end = data.Length;
        return Encoding.UTF8.GetString(data, (int)at, end - (int)at);
    }
}
