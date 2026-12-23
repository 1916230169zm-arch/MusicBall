using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace MusicBall;

public static class LyricMap
{
    const int MaxChars = 200_000;
    const string Stamp = @"(?<min>[0-9]{1,4}):(?<sec>[0-5]?[0-9])(?:[.,:](?<frac>[0-9]{1,3}))?";
    static readonly Regex Time = new(@"\[" + Stamp + @"\]|<" + Stamp + ">");
    static readonly Regex Metadata = new(@"\G\s*\[([A-Za-z][\w-]*)\s*:([^\]]*)\]");

    public static string ReadFile(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("找不到歌词文件，请检查文件路径。", path);
        string text;
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > 1024 * 1024) throw new InvalidDataException("歌词文件超过 1 MB，请先分段。");
            var bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
            text = Decode(bytes);
        }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException("无法识别歌词编码，请另存为 UTF-8 文本后重试。", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException("无法读取歌词文件，请检查访问权限和文件占用情况。", ex);
        }
        CheckLength(text);
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("歌词文件为空，请选择有内容的文件。");
        if (text.Any(c => char.IsControl(c) && !char.IsWhiteSpace(c)))
            throw new InvalidDataException("歌词中含有无效字符，请使用 TXT 或 LRC 文本文件。");
        return text;
    }

    static string Decode(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(Encoding.Unicode.Preamble)) return new UnicodeEncoding(false, true, true).GetString(data[2..]);
        if (data.StartsWith(Encoding.BigEndianUnicode.Preamble)) return new UnicodeEncoding(true, true, true).GetString(data[2..]);
        var utf8 = new UTF8Encoding(false, true);
        if (data.StartsWith(Encoding.UTF8.Preamble)) return utf8.GetString(data[3..]);
        // BOM-less UTF-16 usually reveals its byte order in the ASCII timestamps.
        if (data.Length % 2 == 0 && data.Contains((byte)0))
        {
            int little = 0, big = 0;
            for (int i = 0; i < data.Length; i += 2)
            {
                if (data[i + 1] == 0 && data[i] is >= 32 and <= 126) little++;
                if (data[i] == 0 && data[i + 1] is >= 32 and <= 126) big++;
            }
            if (Math.Max(little, big) >= 3 && Math.Max(little, big) > 2 * Math.Min(little, big))
                return new UnicodeEncoding(big > little, false, true).GetString(data);
        }
        try { return utf8.GetString(data); }
        catch (DecoderFallbackException)
        {
            var gb = CodePagesEncodingProvider.Instance.GetEncoding(54936,
                EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            if (gb == null) throw;
            return gb.GetString(data);
        }
    }

    static void CheckLength(string text)
    {
        if (text.Length > MaxChars) throw new FormatException("歌词最多支持 20 万个字符，请分段使用。");
    }

    // Each hit represents a complete chord. A timed line owns [start, next start),
    // including silent lines that explicitly end the preceding lyric.
    public static string[] Align(string? text, double[] hits)
    {
        var labels = new string[hits.Length];
        Array.Fill(labels, "");
        if (string.IsNullOrEmpty(text) || hits.Length == 0) return labels;
        CheckLength(text);

        var cues = new SortedDictionary<int, string[]>();
        var plain = new StringBuilder();
        int offset = 0, cueCount = 0;
        using var lines = new StringReader(text.TrimStart('\uFEFF'));
        while (lines.ReadLine() is { } line)
        {
            int header = 0;
            foreach (Match meta in Metadata.Matches(line))
            {
                if (meta.Groups[1].Value.Equals("offset", StringComparison.OrdinalIgnoreCase))
                    int.TryParse(meta.Groups[2].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out offset);
                header = meta.Index + meta.Length;
            }
            line = line[header..];
            var tags = Time.Matches(line);
            if (tags.Count == 0)
            {
                if (cues.Count == 0) plain.AppendLine(line);
                continue;
            }

            // Consecutive [times] repeat a line. Shift its <word times> by the
            // same amount and share the token arrays between repetitions.
            int prefix = 1;
            while (prefix < tags.Count && tags[prefix - 1].ValueSpan[0] == '[' && tags[prefix].ValueSpan[0] == '[')
            {
                int gap = tags[prefix - 1].Index + tags[prefix - 1].Length;
                if (!line.AsSpan(gap..tags[prefix].Index).IsWhiteSpace()) break;
                prefix++;
            }
            if ((long)prefix * (tags.Count - prefix + 1) > MaxChars - cueCount)
                throw new FormatException("歌词中重复的时间标签过多，请分段使用。");
            var times = tags.Select(Milliseconds).ToArray();
            for (int i = prefix - 1; i < tags.Count; i++)
            {
                int start = tags[i].Index + tags[i].Length;
                int end = i + 1 < tags.Count ? tags[i + 1].Index : line.Length;
                var words = Tokens(line[start..end]);
                int delta = i == prefix - 1 ? 0 : times[i] - times[0];
                for (int j = 0; j < prefix; j++)
                {
                    int time = times[j] + delta;
                    // Keep the first language when a translation uses the same stamp.
                    if (!cues.TryGetValue(time, out var existing) || existing.Length == 0)
                        cues[time] = words;
                    cueCount++;
                }
            }
        }

        if (cues.Count == 0)
            Place(Tokens(plain.ToString()), labels, 0, hits.Length, false);
        else
        {
            int first = 0;
            string[] previous = [];
            foreach (var (time, words) in cues)
            {
                // Positive LRC offsets advance lyrics. Allow sub-sample roundoff.
                double start = (time - (double)offset) / 1000;
                int next = first;
                while (next < hits.Length && hits[next] < start - 1e-8) next++;
                Place(previous, labels, first, next, true);
                first = next;
                previous = words;
            }
            Place(previous, labels, first, hits.Length, true);
        }
        return labels;
    }

    static int Milliseconds(Match match)
    {
        int minutes = int.Parse(match.Groups["min"].ValueSpan, CultureInfo.InvariantCulture);
        int seconds = int.Parse(match.Groups["sec"].ValueSpan, CultureInfo.InvariantCulture);
        var fraction = match.Groups["frac"].ValueSpan;
        int ms = fraction.IsEmpty ? 0 : int.Parse(fraction, CultureInfo.InvariantCulture) *
            (fraction.Length == 1 ? 100 : fraction.Length == 2 ? 10 : 1);
        return (minutes * 60 + seconds) * 1000 + ms;
    }

    static void Place(string[] words, string[] labels, int first, int end, bool timed)
    {
        int count = end - first;
        for (int i = 0, j = 0; i < words.Length && j < count; i++, j++)
        {
            int slot = timed && count > words.Length ? (int)((long)j * count / words.Length) : j;
            string label = words[i];
            if (words.Length - i > count - j && IsCjk(Rune.GetRuneAt(label, 0)) &&
                IsCjk(Rune.GetRuneAt(words[i + 1], 0)))
                label += words[++i];
            labels[first + slot] = label;
        }
    }

    static bool IsCjk(Rune r) => r.Value is >= 0x3040 and <= 0x9fff or >= 0xac00 and <= 0xd7af
        or >= 0xf900 and <= 0xfaff or >= 0xff66 and <= 0xff9f or >= 0x20000 and <= 0x323af;

    static bool IsWord(Rune r) => Rune.IsLetterOrDigit(r) && !IsCjk(r);

    static string[] Tokens(string text)
    {
        var result = new List<string>();
        int start = 0, count = 0, cutoff = 0;
        void Finish(int end)
        {
            if (count > 0) result.Add(count > 8 ? text[start..cutoff] + "…" : text[start..end]);
            count = 0;
        }

        // Traverse graphemes, so surrogate pairs, combining marks and joined
        // emoji stay together on the same key.
        for (int i = 0; i < text.Length;)
        {
            int length = StringInfo.GetNextTextElementLength(text.AsSpan(i));
            int next = i + length;
            if (length > 32 || !Rune.TryGetRuneAt(text, i, out var r)) Finish(i);
            else
            {
                bool keycap = text[next - 1] == '\u20e3';
                bool connector = count > 0 && r.Value is '\'' or '’' or '-' &&
                    next < text.Length && Rune.TryGetRuneAt(text, next, out var after) && IsWord(after);
                if (IsWord(r) && !keycap || connector)
                {
                    if (count++ == 0) start = i;
                    if (count == 7) cutoff = next;
                }
                else
                {
                    Finish(i);
                    if (Rune.IsLetterOrDigit(r) || Rune.IsNumber(r) || keycap ||
                        Rune.GetUnicodeCategory(r) == UnicodeCategory.OtherSymbol && r.Value is not (>= 0x2669 and <= 0x266f))
                        result.Add(text[i..next]);
                }
            }
            i = next;
        }
        Finish(text.Length);
        return result.ToArray();
    }
}
