namespace AzMud.Mapper.Storage;

/// <summary>
/// A BLOB column value (<c>MetaTbl.DrawData</c>, <c>IconTbl.Bitmap</c>). <see cref="Data"/> is the decoded binary
/// data. ZeosLib (cMUD's database layer) stores blobs as SQLite TEXT with NUL written as <c>%0</c> (and, presumably,
/// <c>%</c> as <c>%%</c>); <see cref="StoredAsText"/> records whether the value used that representation so it is written
/// back the same way.
/// </summary>
public sealed record MapBlob(byte[] Data, bool StoredAsText = true)
{
    /// <summary>Decodes ZeosLib escaping: <c>%0</c> → 0x00, <c>%%</c> → <c>%</c>.</summary>
    public static byte[] Unescape(ReadOnlySpan<byte> raw)
    {
        if (raw.IndexOf((byte)'%') < 0) return raw.ToArray();
        var result = new List<byte>(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            var b = raw[i];
            if (b == (byte)'%' && i + 1 < raw.Length)
            {
                if (raw[i + 1] == (byte)'0')
                {
                    result.Add(0);
                    i++;
                    continue;
                }
                if (raw[i + 1] == (byte)'%')
                {
                    result.Add((byte)'%');
                    i++;
                    continue;
                }
            }
            result.Add(b);
        }
        return result.ToArray();
    }

    /// <summary>Encodes binary data with ZeosLib escaping (the inverse of <see cref="Unescape"/>).</summary>
    public static byte[] Escape(ReadOnlySpan<byte> data)
    {
        var result = new List<byte>(data.Length + 16);
        foreach (var b in data)
        {
            if (b == 0)
            {
                result.Add((byte)'%');
                result.Add((byte)'0');
            }
            else if (b == (byte)'%')
            {
                result.Add((byte)'%');
                result.Add((byte)'%');
            }
            else result.Add(b);
        }
        return result.ToArray();
    }
}
