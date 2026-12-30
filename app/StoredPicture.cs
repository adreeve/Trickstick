using System.Text;

namespace TrickstickLoader;

/// <summary>Decodes pictures read back from the wand, which stores them in its own format. See PROTOCOL.md.</summary>
public static class StoredPicture
{
    public const int ReadLength = 61440;            // what the wand sends for one block
    const int BlockLength = 65536, NameLength = 16, ColumnLength = 576, Columns = 160;
    const int FirstMissing = (ReadLength - NameLength) / ColumnLength;
    const int AfterMissing = (BlockLength - NameLength + ColumnLength - 1) / ColumnLength;

    // Stored 12-bit brightness for each 8-bit level, measured from a real wand.
    static readonly int[] Levels =
    [
        0, 0, 1, 1, 2, 2, 3, 3, 4, 5, 6, 7, 8, 9, 10, 11,
        12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27,
        28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43,
        44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59,
        60, 61, 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 75, 77,
        79, 81, 83, 85, 87, 90, 93, 96, 99, 102, 105, 108, 111, 115, 119, 123,
        127, 131, 136, 141, 146, 151, 156, 162, 168, 174, 180, 187, 194, 201, 208, 216,
        224, 233, 242, 251, 260, 270, 280, 290, 300, 311, 322, 333, 345, 357, 369, 382,
        405, 418, 432, 446, 460, 475, 490, 493, 495, 508, 520, 533, 546, 559, 573, 587,
        601, 615, 629, 644, 659, 674, 690, 705, 721, 737, 754, 770, 787, 804, 822, 840,
        857, 876, 894, 913, 932, 951, 971, 991, 1011, 1032, 1052, 1074, 1095, 1117, 1139, 1161,
        1183, 1206, 1229, 1253, 1277, 1301, 1325, 1350, 1375, 1401, 1427, 1453, 1479, 1506, 1533, 1560,
        1588, 1616, 1645, 1674, 1703, 1733, 1762, 1793, 1823, 1854, 1886, 1918, 1950, 1982, 2015, 2048,
        2082, 2116, 2151, 2186, 2221, 2256, 2292, 2329, 2366, 2403, 2441, 2479, 2517, 2556, 2596, 2635,
        2676, 2716, 2757, 2799, 2841, 2883, 2926, 2969, 3013, 3057, 3102, 3147, 3193, 3239, 3285, 3332,
        3380, 3428, 3476, 3525, 3574, 3624, 3674, 3725, 3777, 3828, 3881, 3933, 3987, 4041, 4095, 4095,
    ];

    public static bool IsEmpty(byte[] first) => first.Take(NameLength).All(b => b == 0xFF);
    public static string NameOf(byte[] first) => Encoding.Latin1.GetString(first, 0, NameLength);

    /// <summary>
    /// Builds the picture from the slot's two blocks. The columns the wand can't send are blended from their neighbors.
    /// MayBeIncomplete is true if the last column is blank memory, which also looks like pure white.
    /// </summary>
    public static (Bitmap Picture, bool MayBeIncomplete) Decode(byte[] first, byte[] second)
    {
        var stored = new byte[NameLength + Columns * ColumnLength];
        Array.Copy(first, stored, ReadLength);
        Array.Copy(second, 0, stored, BlockLength, stored.Length - BlockLength);

        var picture = new Bitmap(StickImage.Width, StickImage.Height);
        for (int c = 0; c < Columns; c++)
        {
            if (c is >= FirstMissing and < AfterMissing) continue;
            int start = NameLength + c * ColumnLength;
            for (int led = 0; led < StickImage.Height; led++)
            {
                int Level(int place)    // 0 blue, 1 red, 2 green
                {
                    int bit = 12 * (led % 32) + 4 * place + led / 32, value = 0;
                    for (int layer = 0; layer < 12; layer++)
                        value |= (stored[start + layer * 48 + bit / 8] >> (7 - bit % 8) & 1) << layer;
                    int level = Array.FindIndex(Levels, l => l >= value);
                    return level < 0 ? 255 : level;
                }
                picture.SetPixel(Columns - 1 - c, led, Color.FromArgb(Level(1), Level(2), Level(0)));
            }
        }
        for (int c = FirstMissing; c < AfterMissing; c++)
            for (int y = 0; y < StickImage.Height; y++)
            {
                const int a = FirstMissing - 1, b = AfterMissing;
                Color m = picture.GetPixel(Columns - 1 - a, y), n = picture.GetPixel(Columns - 1 - b, y);
                int Mix(int p, int q) => (int)Math.Round(p + (q - p) * (c - a) / (double)(b - a));
                picture.SetPixel(Columns - 1 - c, y, Color.FromArgb(Mix(m.R, n.R), Mix(m.G, n.G), Mix(m.B, n.B)));
            }
        return (picture, stored[^ColumnLength..].All(x => x == 0xFF));
    }
}
