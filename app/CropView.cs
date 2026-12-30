using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace TrickstickLoader;

/// <summary>Shows a picture in the wand's 5:4 frame. Drag to move, wheel to zoom.</summary>
public sealed class CropView : Control
{
    Bitmap? image;
    float scale = 1, left, top;   // position in wand pixels (160 x 128)
    Point drag;

    bool wandView = true;

    public event Action? ViewChanged;

    /// <summary>Show the actual 160 x 128 pixels that will be sent, instead of the sharper original.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool WandView { get => wandView; set { wandView = value; Invalidate(); } }

    public CropView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Color.Black; ForeColor = Color.Silver;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Bitmap? Picture
    {
        get => image;
        set { if (!ReferenceEquals(image, value)) image?.Dispose(); image = value; Fill(); }
    }

    float FitScale => Math.Min(160f / image!.Width, 128f / image.Height);
    float FillScale => Math.Max(160f / image!.Width, 128f / image.Height);
    float MaxScale => Math.Max(FillScale * 8, 1);

    public void Fit() { if (image != null) Center(FitScale); }
    public void Fill() { if (image != null) Center(FillScale); else Changed(); }
    void Center(float s)
    {
        scale = s; left = (160 - image!.Width * s) / 2; top = (128 - image.Height * s) / 2; Changed();
    }
    public void Turn(RotateFlipType how)
    {
        if (image == null) return;
        bool whole = scale < FillScale * 0.999f;
        image.RotateFlip(how);
        if (whole) Fit(); else Fill();
    }

    /// <summary>Zoom from 0 (whole picture) to 100 (closest).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Zoom
    {
        get => image == null ? 0 : (int)Math.Round(100 * Math.Log(scale / FitScale) / Math.Log(MaxScale / FitScale));
        set { if (image != null) ZoomTo((float)(FitScale * Math.Pow(MaxScale / FitScale, value / 100.0)), 80, 64); }
    }

    void ZoomTo(float s, float x, float y)
    {
        s = Math.Clamp(s, FitScale, MaxScale);
        left = x - (x - left) * s / scale; top = y - (y - top) * s / scale; scale = s;
        Limit(); Changed();
    }

    void Limit()
    {
        static float Axis(float pos, float size, float frame) =>
            size <= frame ? (frame - size) / 2 : Math.Clamp(pos, frame - size, 0);
        left = Axis(left, image!.Width * scale, 160); top = Axis(top, image.Height * scale, 128);
    }

    void Changed() { Invalidate(); ViewChanged?.Invoke(); }

    void Draw(Graphics g, float zoom)
    {
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);   // no dark fringe at the edges
        float x = left * zoom, y = top * zoom, w = image!.Width * scale * zoom, h = image.Height * scale * zoom;
        g.DrawImage(image, [new PointF(x, y), new PointF(x + w, y), new PointF(x, y + h)],
            new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel, edges);
    }

    /// <summary>The framed picture at the wand's size.</summary>
    public Bitmap Render()
    {
        var result = new Bitmap(StickImage.Width, StickImage.Height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(result);
        g.Clear(Color.Black);
        if (image != null) Draw(g, 1);
        return result;
    }

    /// <summary>Draws each wand pixel as a round light with black around it. Each cell is size x size.</summary>
    static Bitmap DrawAsLeds(Bitmap pixels, int size)
    {
        // How much of each point in a cell the round light covers, 0 to 256.
        const int fine = 8;
        var cover = new int[size * size];
        for (int i = 0; i < cover.Length; i++)
        {
            int inside = 0;
            for (int s = 0; s < fine * fine; s++)
            {
                double x = (i % size + (s % fine + 0.5) / fine) / size - 0.5, y = (i / size + (s / fine + 0.5) / fine) / size - 0.5;
                if (x * x + y * y <= 0.45 * 0.45) inside++;
            }
            cover[i] = size < 3 ? 256 : inside * 256 / (fine * fine);   // too small for round dots
        }

        int w = pixels.Width, h = pixels.Height;
        var from = new int[w * h];
        var source = pixels.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        System.Runtime.InteropServices.Marshal.Copy(source.Scan0, from, 0, from.Length);
        pixels.UnlockBits(source);

        var to = new int[from.Length * size * size];
        for (int y = 0, i = 0; y < h * size; y++)
            for (int x = 0; x < w * size; x++, i++)
            {
                int c = from[y / size * w + x / size], k = cover[y % size * size + x % size];
                to[i] = ((c >> 16 & 255) * k >> 8) << 16 | ((c >> 8 & 255) * k >> 8) << 8 | (c & 255) * k >> 8;
            }
        var result = new Bitmap(w * size, h * size, PixelFormat.Format32bppRgb);
        var target = result.LockBits(new Rectangle(0, 0, result.Width, result.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        System.Runtime.InteropServices.Marshal.Copy(to, 0, target.Scan0, to.Length);
        result.UnlockBits(target);
        return result;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (image != null && wandView)
        {
            using var pixels = Render();
            using var dots = DrawAsLeds(pixels, Math.Max(1, Width / 160));
            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.DrawImage(dots, new Rectangle(0, 0, Width, Height), 0, 0, dots.Width, dots.Height, GraphicsUnit.Pixel);
            return;
        }
        if (image != null) { Draw(e.Graphics, Width / 160f); return; }
        TextRenderer.DrawText(e.Graphics, "Drop a picture here, or click to open one", Font, ClientRectangle, ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); drag = e.Location; base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (image != null && e.Button == MouseButtons.Left)
        {
            float z = Width / 160f;
            left += (e.X - drag.X) / z; top += (e.Y - drag.Y) / z; drag = e.Location;
            Limit(); Changed();
        }
        base.OnMouseMove(e);
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (image != null)
            ZoomTo(scale * MathF.Pow(1.1f, e.Delta / 120f), e.X * 160f / Width, e.Y * 160f / Width);
    }
}
