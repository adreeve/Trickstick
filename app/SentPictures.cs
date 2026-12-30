using System.Drawing.Imaging;

namespace TrickstickLoader;

public enum PlaceState { Unknown, Sent, Read, MayBeIncomplete, Empty }

/// <summary>Copies of the pictures sent to or read from each Trickstick, kept separately for each one.</summary>
public sealed class SentPictures(string? root = null)
{
    readonly string root = root ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrickstickLoader", "Sent");

    public StickInfo? Stick { get; private set; }

    string FolderFor(StickInfo stick) => Path.Combine(root, stick.Key);
    string? FileFor(int picture) => Stick == null ? null : Path.Combine(FolderFor(Stick), $"picture_{picture:00}.png");

    /// <summary>Tricksticks used on this PC before, most recent first.</summary>
    public List<StickInfo> Known()
    {
        var known = new List<(DateTime Used, StickInfo Stick)>();
        try
        {
            if (!Directory.Exists(root)) return [];
            foreach (string folder in Directory.GetDirectories(root))
            {
                string nameFile = Path.Combine(folder, "name.txt");
                if (File.Exists(nameFile) && ulong.TryParse(Path.GetFileName(folder),
                        System.Globalization.NumberStyles.HexNumber, null, out ulong address))
                    known.Add((File.GetLastWriteTimeUtc(nameFile), new(address, File.ReadAllText(nameFile).Trim())));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return [.. known.OrderByDescending(k => k.Used).Select(k => k.Stick)];
    }

    /// <summary>Switches to a stick's list.</summary>
    public void Select(StickInfo? stick) => Stick = stick;

    /// <summary>Remembers the selected stick as the last one used.</summary>
    public void Remember()
    {
        if (Stick == null) return;
        Directory.CreateDirectory(FolderFor(Stick));
        File.WriteAllText(Path.Combine(FolderFor(Stick), "name.txt"), Stick.Name);
    }

    public Bitmap? Get(int picture)
    {
        try { return FileFor(picture) is { } file && File.Exists(file) ? StickImage.Load(file) : null; }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    string? NoteFor(int picture) => FileFor(picture) is { } file ? Path.ChangeExtension(file, ".txt") : null;

    /// <summary>What we know about a place, and the name stored with its picture (blank if unknown).</summary>
    public (PlaceState State, string Name) About(int picture)
    {
        try
        {
            if (NoteFor(picture) is { } note && File.Exists(note))
            {
                string[] lines = File.ReadAllLines(note);
                if (lines.Length > 0 && Enum.TryParse(lines[0], out PlaceState state)) return (state, lines.Length > 1 ? lines[1] : "");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return (File.Exists(FileFor(picture)) ? PlaceState.Sent : PlaceState.Unknown, "");
    }

    public void Save(int picture, Bitmap image, PlaceState state, string name)
    {
        string file = FileFor(picture) ?? throw new InvalidOperationException("No Trickstick selected.");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        image.Save(file, ImageFormat.Png);
        File.WriteAllLines(NoteFor(picture)!, [state.ToString(), name]);
    }

    public void MarkEmpty(int picture)
    {
        Forget(picture);
        if (NoteFor(picture) is { } note) { Directory.CreateDirectory(Path.GetDirectoryName(note)!); File.WriteAllLines(note, [nameof(PlaceState.Empty)]); }
    }

    /// <summary>Called before sending: once erasing starts, the old copy is no longer true.</summary>
    public void Forget(int picture)
    {
        foreach (string? file in new[] { FileFor(picture), NoteFor(picture) })
            if (file != null && File.Exists(file)) File.Delete(file);
    }
}
