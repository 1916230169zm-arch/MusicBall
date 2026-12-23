namespace MusicBall;

public static class Phrases
{
    static readonly (string Name, string Music)[] Library =
    [
        ("星光琶音", "[1,1]/ 5/ 7/ 3'/ [6,1']/ 6/ 5/ 3/ | [4,4]/ 6/ 1'/ 3'/ [5,2']/ 7/ [131']"),
        ("流星上行", "5,// 6,// 1// 2// 3// 2// 3// 5// 6// 5// 6// 7// [51']"),
        ("轻快和弦", "1,/ [135]/ 0// [135]// [136]/ 6,/ [136]/ 0/ [135]/ | 4,/ [146]/ 0// [146]// [257]/ 5,/ [257]/ [135]"),
        ("晚安尾奏", "[2,41']/ 6/ 4 [5,41']/ 2'/ [5,47] | [1,31'] 5/ 3/ [1,351']-")
    ];

    public static string[] Names { get; } = Library.Select(p => p.Name).ToArray();

    public static Score Create(int index, int bpm)
    {
        if ((uint)index >= Library.Length)
            throw new ArgumentOutOfRangeException(nameof(index), "请选择列表中的乐句。");
        return Parse(Library[index].Music, bpm);
    }

    public static Score Parse(string text, int bpm)
    {
        if (bpm is < 40 or > 300)
            throw new ArgumentOutOfRangeException(nameof(bpm), "速度应为 40 到 300 BPM。");
        if (string.IsNullOrEmpty(text)) throw new FormatException("请输入简谱，例如 1 3 5 [135]-。");
        if (text.Length > 4096) throw new FormatException("一段简谱最多 4096 个字符，请分段插入。");

        // Keep original positions for errors, including full-width input.
        var symbols = text.ToCharArray();
        for (int j = 0; j < symbols.Length; j++)
            symbols[j] = symbols[j] switch
            {
                >= '！' and <= '～' => (char)(symbols[j] - '！' + '!'),
                '‘' or '’' or '′' => '\'',
                '、' => ',',
                '【' => '[',
                '】' => ']',
                '—' or '–' or '−' => '-',
                _ => symbols[j]
            };

        int i = 0;
        char Peek() => i < symbols.Length ? symbols[i] : '\0';
        void SkipSpace() { while (char.IsWhiteSpace(Peek())) i++; }
        FormatException Error(string reason, int? position = null) => new($"简谱第 {(position ?? i) + 1} 个字符附近，{reason}");

        int ReadPitch()
        {
            ReadOnlySpan<int> pitches = [60, 62, 64, 65, 67, 69, 71];
            int pitch = pitches[symbols[i++] - '1'];
            char octave = Peek();
            while (Peek() is '\'' or ',')
            {
                if (Peek() != octave) throw Error("同一音符不能混用升、降八度标记。");
                pitch += octave == '\'' ? 12 : -12;
                if (pitch is < 0 or > 127) throw Error("音高超出 MIDI 范围，请减少八度标记。");
                i++;
            }
            return pitch;
        }

        // Count quarter beats exactly. All voices on one impact share both timestamps.
        double Seconds(int ticks) => ticks * 15.0 / bpm;
        int cursor = 0;
        var notes = new List<Note>();
        Span<int> chord = stackalloc int[8];
        while (i < symbols.Length)
        {
            if (char.IsWhiteSpace(Peek()) || Peek() == '|') { i++; continue; }
            int startIndex = i, count = 0;
            if (Peek() == '0') i++;
            else if (Peek() is >= '1' and <= '7') chord[count++] = ReadPitch();
            else if (Peek() == '[')
            {
                i++;
                SkipSpace();
                while (Peek() != ']')
                {
                    if (i == symbols.Length) throw Error("和弦缺少右括号 ]。", startIndex);
                    if (Peek() is < '1' or > '7') throw Error("和弦内请写 1 到 7 和八度标记，时值写在 ] 后面。");
                    if (count == chord.Length) throw Error("一个和弦最多包含 8 个音。");
                    int pitchIndex = i;
                    int pitch = ReadPitch();
                    if (chord[..count].Contains(pitch)) throw Error("同一和弦内出现了重复音，请删除或调整八度。", pitchIndex);
                    chord[count++] = pitch;
                    SkipSpace();
                }
                if (count < 2) throw Error("和弦至少需要两个音，例如 [13] 或 [135]。");
                i++;
            }
            else if (Peek() is '-' or '/') throw Error("时值标记要写在音符、休止符或和弦后，例如 1/ 0 [135]-。");
            else if (Peek() is '\'' or ',') throw Error("八度标记要紧跟 1 到 7，例如 1' 或 5,。");
            else throw Error($"无法识别“{Peek()}”，请用 1 到 7 表示音符，0 表示休止。");

            int length = 4;
            SkipSpace();
            while (Peek() == '/')
            {
                if (length == 1) throw Error("最多连续使用两个 /，即四分之一拍。");
                length /= 2;
                i++;
                SkipSpace();
            }
            while (Peek() == '-')
            {
                length += 4;
                i++;
                SkipSpace();
            }
            if (cursor + length > 512 * 4) throw Error("一段简谱最长 512 拍，请分段插入。", startIndex);
            if (notes.Count + count > 2048) throw Error("一段简谱最多 2048 个音符，请分段插入。", startIndex);

            double start = Seconds(cursor), end = Seconds(cursor + length);
            int accent = (cursor % 16) switch { 0 => 106, 8 => 100, 4 or 12 => 95, _ => 85 };
            for (int j = 0; j < count; j++)
                notes.Add(new(start, end, chord[j], accent - 5 * (count - 1)));
            cursor += length;
        }
        if (notes.Count == 0) throw new FormatException("简谱至少需要一个发声的音符，请输入 1 到 7。");
        return new(notes.ToArray(), Seconds(cursor));
    }
}
