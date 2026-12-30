using System.Drawing.Imaging;

namespace TrickstickLoader;

/// <summary>Picture format and slot rules. See PROTOCOL.md.</summary>
public static class StickImage
{
    public const int Width = 160, Height = 128, ByteCount = Width * Height * 3;
    public const int PictureCount = 50;

    /// <summary>Pictures 1-50 use the even slots 0-98. Higher slots wrap or can't be reached.</summary>
    public static byte SlotFor(int picture) =>
        picture is >= 1 and <= PictureCount ? (byte)((picture - 1) * 2)
            : throw new ArgumentOutOfRangeException(nameof(picture));

    /// <summary>Columns right to left, each top to bottom, as blue, green, red.</summary>
    public static byte[] Encode(Bitmap image)
    {
        if (image.Width != Width || image.Height != Height)
            throw new ArgumentException($"Picture must be {Width} x {Height}.");
        var data = new byte[ByteCount];
        int i = 0;
        for (int x = Width - 1; x >= 0; x--)
            for (int y = 0; y < Height; y++)
            {
                Color c = image.GetPixel(x, y);
                data[i++] = c.B; data[i++] = c.G; data[i++] = c.R;
            }
        return data;
    }

    /// <summary>Loads a picture without locking the file, applying the camera's rotation tag.</summary>
    public static Bitmap Load(string path)
    {
        using var stream = new MemoryStream(File.ReadAllBytes(path));
        using var source = Image.FromStream(stream);
        const int orientationTag = 0x112;
        if (source.PropertyIdList.Contains(orientationTag))
        {
            var flip = source.GetPropertyItem(orientationTag)?.Value?[0] switch
            {
                2 => RotateFlipType.RotateNoneFlipX, 3 => RotateFlipType.Rotate180FlipNone,
                4 => RotateFlipType.Rotate180FlipX, 5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone, 7 => RotateFlipType.Rotate270FlipX,
                8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone
            };
            source.RotateFlip(flip);
        }
        return Copy(source);
    }

    public static Bitmap Copy(Image source)
    {
        var copy = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(copy);
        g.DrawImage(source, new Rectangle(0, 0, copy.Width, copy.Height),
            0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
        return copy;
    }
}
