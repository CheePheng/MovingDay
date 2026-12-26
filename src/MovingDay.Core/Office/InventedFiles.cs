using System.Globalization;
using System.Text;

namespace MovingDay.Office;

/// <summary>Small but real files: pictures that any browser shows, and PDFs with one page of text.</summary>
static class InventedFiles
{
    static readonly Dictionary<char, int> Colours = new()
    {
        ['.'] = 0xCFE3EA, // sky
        ['~'] = 0x3E7C94, // water
        ['w'] = 0xF6F4EC, // white
        ['b'] = 0x7A5230, // brown
        ['l'] = 0xC79A6B, // light brown
        ['k'] = 0x20272B, // black
        ['r'] = 0xC8412F, // red
        ['y'] = 0xF2C14B, // yellow
        ['g'] = 0x9AA5A8, // grey
        ['n'] = 0x1D3A52, // night
    };

    public static readonly string[] Otter =
    [
        "................",
        "......bbbb......",
        ".....bbbbbb.....",
        ".....bkbbkb.....",
        ".....bllllb.....",
        "......lkkl......",
        ".....bbllbb.....",
        "~~~~bblwwlbb~~~~",
        "~~~~bblwwlbb~~~~",
        "~~~~~bbbbbb~~~~~",
        "~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~",
    ];

    public static readonly string[] Boat =
    [
        "................",
        ".......k........",
        ".......kw.......",
        ".......kww......",
        ".......kwww.....",
        ".......kwwww....",
        ".......k........",
        "...rrrrrrrrrr...",
        "~~~~rrrrrrrr~~~~",
        "~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~",
    ];

    public static readonly string[] Lamp =
    [
        "nnnnnnnnnnnnnnnn",
        "nnnnnkkkkkknnnnn",
        "nnnnnkyyyyknnnnn",
        "nnnnnkyyyyknnnnn",
        "nnnnnkkkkkknnnnn",
        "nnnnnnnkknnnnnnn",
        "nnnnnnnkknnnnnnn",
        "nnnnnnnkknnnnnnn",
        "nnnnnnnkknnnnnnn",
        "bbbbbbbbbbbbbbbb",
        "~~b~~~~~~~~~~b~~",
        "~~b~~~~~~~~~~b~~",
    ];

    public static readonly string[] Fog =
    [
        "gggggggggggggggg",
        "gggggggggggggggg",
        "ggggkgggggggkggg",
        "ggggkwggggggkwgg",
        "ggggkwwgggggkwwg",
        "ggggkgggggggkggg",
        "gwwwwwwwgrrrrrrr",
        "ggwwwwwggggrrrrg",
        "gggggggggggggggg",
        "g~~gg~~gg~~gg~~g",
        "gggggggggggggggg",
        "gg~~gg~~gg~~gg~~",
    ];

    public static readonly string[] Buoy =
    [
        "................",
        ".......yy.......",
        ".......kk.......",
        "......rrrr......",
        "......wwww......",
        "......rrrr......",
        ".....rrrrrr.....",
        "~~~~~wwwwww~~~~~",
        "~~~~~~rrrr~~~~~~",
        "~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~",
        "~~~~~~~~~~~~~~~~",
    ];

    public static readonly string[][] Pictures = [Otter, Boat, Lamp, Fog, Buoy];

    /// <summary>A BMP with 16 colours, four times as large as the drawing. The camera adds a few specks, so no two pictures are the same.</summary>
    public static byte[] Picture(string[] drawing, Dice dice)
    {
        const int Scale = 4;
        var (width, height) = (drawing[0].Length * Scale, drawing.Length * Scale);
        var line = (width / 2 + 3) / 4 * 4;
        const int Start = 14 + 40 + 16 * 4;
        var file = new byte[Start + line * height];
        var head = new BinaryWriter(new MemoryStream(file));
        head.Write("BM"u8);
        foreach (var number in (int[])[file.Length, 0, Start, 40, width, height]) head.Write(number);
        head.Write((short)1);
        head.Write((short)4);
        foreach (var number in (int[])[0, line * height, 2835, 2835, 16, 0]) head.Write(number);
        foreach (var colour in Colours.Values) head.Write(colour);

        var places = Colours.Keys.Select((letter, place) => (letter, place)).ToDictionary(pair => pair.letter, pair => pair.place);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                Dot(x, y, places[drawing[drawing.Length - 1 - y / Scale][x / Scale]]); // the last line comes first

        for (var i = 0; i < 6; i++) Dot(dice.Below(width), dice.Below(height), dice.Below(Colours.Count));
        return file;

        void Dot(int x, int y, int colour)
        {
            ref var two = ref file[Start + y * line + x / 2];
            two = (byte)(x % 2 == 0 ? (two & 0x0F) | (colour << 4) : (two & 0xF0) | colour);
        }
    }

    /// <summary>A PDF with one page. The first line is the heading.</summary>
    public static byte[] Page(params string[] lines)
    {
        var text = new StringBuilder("BT /F1 18 Tf 60 760 Td 0 -10 Td\n");
        for (var i = 0; i < lines.Length; i++)
        {
            if (i == 1) text.Append("/F1 11 Tf 0 -14 Td\n");
            var safe = lines[i].Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);
            text.Append(CultureInfo.InvariantCulture, $"({safe}) Tj 0 -18 Td\n");
        }

        text.Append("ET");
        string[] parts =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 5 0 R /Resources << /Font << /F1 4 0 R >> >> >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            $"<< /Length {text.Length} >>\nstream\n{text}\nendstream",
        ];

        var file = new StringBuilder("%PDF-1.4\n");
        var places = new List<int>();
        for (var i = 0; i < parts.Length; i++)
        {
            places.Add(file.Length);
            file.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{parts[i]}\nendobj\n");
        }

        var table = file.Length;
        file.Append(CultureInfo.InvariantCulture, $"xref\n0 {parts.Length + 1}\n0000000000 65535 f \n");
        foreach (var place in places) file.Append(CultureInfo.InvariantCulture, $"{place:0000000000} 00000 n \n");
        file.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {parts.Length + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(file.ToString());
    }
}
