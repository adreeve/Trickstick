namespace TrickstickLoader;

public sealed class MainForm : Form
{
    readonly StickClient stick = new();
    readonly SentPictures sent;
    readonly CropView crop = new() { Dock = DockStyle.Fill, Margin = new(0), AllowDrop = true, Cursor = Cursors.Hand };
    readonly TrackBar zoom = new() { Maximum = 100, TickStyle = TickStyle.None, Dock = DockStyle.Fill };
    readonly ListView pictures = new()
    {
        Dock = DockStyle.Fill, View = View.LargeIcon, MultiSelect = false, HideSelection = false, BorderStyle = BorderStyle.FixedSingle
    };
    readonly ImageList thumbs = new() { ImageSize = new(80, 64), ColorDepth = ColorDepth.Depth24Bit };
    readonly ComboBox sticks = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, Anchor = AnchorStyles.Left, Margin = new(3, 6, 3, 6) };
    readonly Label link = new() { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new(10, 8, 3, 8) };
    readonly Button find = MakeButton("Find Tricksticks"), send = MakeButton("Send to Trickstick"),
        read = MakeButton("Read this picture"), readAll = MakeButton("Read all"), savePicture = MakeButton("Save to PC...");
    readonly ProgressBar progress = new() { Dock = DockStyle.Fill, Margin = new(3, 8, 3, 8) };
    readonly Label status = new() { AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new(6) };
    readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    readonly TabPage picturePage = new("Pictures") { Padding = new(8), UseVisualStyleBackColor = true };
    readonly TabPage settingsPage = new("Settings") { Padding = new(12), UseVisualStyleBackColor = true };
    readonly ToolTip hints = new();
    bool busy, uploading, readingAll, stopReading, updatingZoom, fillingSticks;
    Color flashColor = Color.White;

    public MainForm(SentPictures? store = null)
    {
        sent = store ?? new SentPictures();
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new(96, 96);
        Font = new Font("Segoe UI", 10); Text = "Trickstick Loader (unofficial)";
        ClientSize = new(1180, 870); MinimumSize = new(860, 600); StartPosition = FormStartPosition.CenterScreen;

        BuildPicturePage(); BuildSettingsPage();
        tabs.TabPages.AddRange([picturePage, settingsPage]);

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new(8, 8, 8, 4) };
        top.Controls.AddRange([MakeLabel("1. Choose your Trickstick."), sticks, find, link]);

        var bottom = Table(2, 1); bottom.Dock = DockStyle.Bottom; bottom.AutoSize = true; bottom.Padding = new(8);
        bottom.ColumnStyles.Add(new(SizeType.Percent, 100)); bottom.ColumnStyles.Add(new(SizeType.Absolute, 220));
        bottom.Controls.Add(status, 0, 0); bottom.Controls.Add(progress, 1, 0);
        Controls.Add(tabs); Controls.Add(top); Controls.Add(bottom);

        find.Click += async (_, _) => await FindSticksAsync();
        sticks.SelectedIndexChanged += async (_, _) => { if (!fillingSticks) await StickChosenAsync(); };
        send.Click += async (_, _) => await SendPictureAsync();
        stick.Disconnected += () => { if (IsHandleCreated) BeginInvoke(() => { if (!busy) Say("The Trickstick disconnected. It turns itself off when idle."); UpdateButtons(); }); };
        status.Text = "To connect: with the Trickstick off, hold the bottom button (nearest the grip), then press the top button too, so the blue light comes on.";
        FillSticks(sent.Known(), select: 0);
        ShowStick();
        Load += (_, _) =>
        {
            var room = Screen.FromControl(this).WorkingArea;
            Size = new(Math.Min(Width, room.Width), Math.Min(Height, room.Height));
            Location = new(room.X + (room.Width - Width) / 2, room.Y + (room.Height - Height) / 2);
        };
    }

    StickInfo? Selected => sticks.SelectedItem as StickInfo;

    void FillSticks(List<StickInfo> list, int select)
    {
        fillingSticks = true;
        sticks.Items.Clear(); sticks.Items.AddRange([.. list]);
        sticks.SelectedIndex = select < list.Count ? select : -1;
        fillingSticks = false;
    }

    /// <summary>Shows the picture list for the selected stick.</summary>
    void ShowStick()
    {
        if (sent.Stick != Selected || pictures.Items.Count == 0) { sent.Select(Selected); LoadThumbnails(); }
        UpdateButtons();
    }

    async Task FindSticksAsync()
    {
        List<StickInfo> found = [];
        await RunAsync("Looking for Tricksticks...", async () =>
        {
            found = await stick.FindAllAsync();
            FillSticks(found, found.Count == 1 ? 0 : found.Count);
            ShowStick();
            if (found.Count > 1) return $"Found {found.Count} Tricksticks. Choose one from the list at the top.";
            return await ConnectSelectedAsync();
        }, always: true);
        if (found.Count > 1) sticks.DroppedDown = true;
    }

    async Task StickChosenAsync()
    {
        ShowStick();
        if (Selected != null) await RunAsync($"Connecting to {Selected.Name}...", ConnectSelectedAsync, always: true);
    }

    /// <summary>Connects to the selected stick if needed. Never falls back to another one.</summary>
    async Task<string> ConnectSelectedAsync()
    {
        await stick.ConnectAsync(Selected ?? throw new StickException("Choose a Trickstick at the top first."));
        sent.Remember();
        UpdateButtons();
        return $"Connected to {Selected.Name}.";
    }

    static Button MakeButton(string text) => new() { Text = text, AutoSize = true, Padding = new(8, 3, 8, 3), Margin = new(3) };
    static TableLayoutPanel Table(int columns, int rows) => new() { ColumnCount = columns, RowCount = rows };
    static Label MakeLabel(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new(3, 8, 12, 8) };

    void BuildPicturePage()
    {
        var grid = Table(2, 4); grid.Dock = DockStyle.Fill;
        grid.ColumnStyles.Add(new(SizeType.Percent, 58)); grid.ColumnStyles.Add(new(SizeType.Percent, 42));
        grid.RowStyles.Add(new(SizeType.AutoSize)); grid.RowStyles.Add(new(SizeType.Percent, 100));
        grid.RowStyles.Add(new(SizeType.AutoSize)); grid.RowStyles.Add(new(SizeType.AutoSize));

        var frame = new Panel { Dock = DockStyle.Fill };
        crop.Dock = DockStyle.None; frame.Controls.Add(crop);
        frame.Resize += (_, _) =>
        {
            int w = Math.Max(160, Math.Min(frame.Width, frame.Height * 5 / 4) / 160 * 160), h = w * 4 / 5;   // whole dots only
            crop.SetBounds((frame.Width - w) / 2, (frame.Height - h) / 2, w, h);
        };
        var tools = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        void Tool(string text, string hint, Action action) { var b = MakeButton(text); b.Click += (_, _) => action(); hints.SetToolTip(b, hint); tools.Controls.Add(b); }
        Tool("Open...", "Choose a picture file from this PC", OpenPicture);
        Tool("Rotate", "Turn the picture a quarter turn clockwise", () => crop.Turn(RotateFlipType.Rotate90FlipNone));
        Tool("Mirror", "Flip the picture left to right", () => crop.Turn(RotateFlipType.RotateNoneFlipX));
        Tool("Show all", "Fit the whole picture in, with black bars if its shape doesn't match", crop.Fit);
        Tool("Fill", "Fill the frame completely, cutting off any edges that don't fit", crop.Fill);
        var wand = new CheckBox { Text = "Show as the Trickstick will (160 x 128)", Checked = true, AutoSize = true, Margin = new(6, 9, 3, 3) };
        wand.CheckedChanged += (_, _) => crop.WandView = wand.Checked;
        hints.SetToolTip(wand, "Untick to see your original picture. This doesn't change what is sent.");
        tools.Controls.Add(wand);

        crop.ViewChanged += () => { updatingZoom = true; zoom.Value = Math.Clamp(crop.Zoom, 0, 100); updatingZoom = false; UpdateButtons(); };
        zoom.ValueChanged += (_, _) => { if (!updatingZoom) crop.Zoom = zoom.Value; };
        crop.Click += (_, _) => { if (crop.Picture == null) OpenPicture(); };
        crop.DragEnter += (_, e) => e.Effect = e.Data!.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        crop.DragDrop += (_, e) => { if (e.Data!.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) LoadPicture(files[0]); };

        pictures.LargeImageList = thumbs;
        pictures.SelectedIndexChanged += (_, _) => UpdateButtons();
        read.Click += async (_, _) => await ReadPictureAsync();
        readAll.Click += async (_, _) => await ReadAllAsync();
        savePicture.Click += (_, _) => SavePicture();
        hints.SetToolTip(read, "Experimental. Copies the selected picture from the Trickstick. Takes up to a minute.");
        hints.SetToolTip(readAll, "Experimental. Checks all 50 places. Takes 25 to 50 minutes.");
        hints.SetToolTip(savePicture, "Save the selected picture as an image file on this PC");
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        actions.Controls.AddRange([send, read, readAll, savePicture]);

        grid.Controls.Add(MakeLabel("2. Choose a picture. Drag to move it, scroll to zoom."), 0, 0);
        grid.Controls.Add(MakeLabel("3. Choose where to put it. This replaces what's there."), 1, 0);
        grid.Controls.Add(frame, 0, 1); grid.Controls.Add(pictures, 1, 1);
        grid.Controls.Add(zoom, 0, 2);
        grid.Controls.Add(new Label { Text = "Gray places haven't been sent or read on this PC. Reading is experimental and not perfect: a narrow strip near the middle can't be read and is filled in, and the right edge may be wrong.", AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new(3, 6, 3, 6) }, 1, 2);
        grid.Controls.Add(tools, 0, 3); grid.Controls.Add(actions, 1, 3);
        picturePage.Controls.Add(grid);
    }

    void BuildSettingsPage()
    {
        var grid = Table(3, 7); grid.Dock = DockStyle.Top; grid.AutoSize = true;
        grid.ColumnStyles.Add(new(SizeType.AutoSize)); grid.ColumnStyles.Add(new(SizeType.Absolute, 340)); grid.ColumnStyles.Add(new(SizeType.Percent, 100));
        int row = 0;
        void Row(string label, Control control, Control? extra = null)
        {
            grid.Controls.Add(MakeLabel(label), 0, row); grid.Controls.Add(control, 1, row);
            if (extra != null) grid.Controls.Add(extra, 2, row);
            row++;
        }
        TrackBar Slider(int min, int start, string name, byte command, Func<int, string> describe, out Label value)
        {
            var bar = new TrackBar { Minimum = min, Maximum = 31, Value = start, Dock = DockStyle.Fill, TickFrequency = 5 };
            var text = MakeLabel(describe(start));
            bar.ValueChanged += (_, _) => text.Text = describe(bar.Value);
            async void Apply() => await SettingAsync($"{name} set.", command, (byte)bar.Value);
            bar.MouseUp += (_, _) => Apply();
            bar.KeyUp += (_, e) => { if (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End) Apply(); };
            value = text; return bar;
        }
        var bright = Slider(0, 31, "Brightness", (byte)'B', v => $"{v * 100 / 31}%", out var brightText);
        Row("Brightness", bright, brightText);
        var stretch = Slider(1, 5, "Stretch", (byte)'N', v => v switch { 1 => "1 (narrowest)", <= 10 => $"{v}", _ => $"{v} (too wide to read by hand)" }, out var stretchText);
        stretch.Maximum = 10; stretch.TickFrequency = 1;
        Row("Stretch", stretch, stretchText);
        var wider = new CheckBox { Text = "Allow wider stretch, for long-exposure photos", AutoSize = true, Margin = new(6, 3, 3, 8) };
        wider.CheckedChanged += (_, _) => { stretch.Maximum = wider.Checked ? 31 : 10; stretch.TickFrequency = wider.Checked ? 5 : 1; };
        Row("", wider);

        var trigger = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var moving = MakeButton("Only when moved"); var always = MakeButton("Always on");
        moving.Click += async (_, _) => await SettingAsync("The picture will play when the Trickstick is moved.", (byte)'s', (byte)'b');
        always.Click += async (_, _) => await SettingAsync("The picture will play all the time. To stop it, turn the Trickstick off and on.", (byte)'s', (byte)'c');
        trigger.Controls.AddRange([moving, always]); Row("Play picture", trigger);

        var flash = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var pick = MakeButton("Color..."); pick.BackColor = flashColor; pick.UseVisualStyleBackColor = false;
        var on = MakeButton("On"); var off = MakeButton("Off");
        pick.Click += (_, _) =>
        {
            using var dialog = new ColorDialog { Color = flashColor, FullOpen = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            flashColor = pick.BackColor = dialog.Color;
            pick.ForeColor = dialog.Color.GetBrightness() < 0.5 ? Color.White : Color.Black;
        };
        on.Click += async (_, _) => await SettingAsync("Solid light on.", (byte)'C', flashColor.B, flashColor.R, flashColor.G, (byte)'F');
        off.Click += async (_, _) => await SettingAsync("Solid light off.", (byte)'f');
        flash.Controls.AddRange([pick, on, off]); Row("Solid light", flash);

        var save = MakeButton("Save settings on the Trickstick");
        save.Click += async (_, _) => await RunAsync($"Connecting to {Selected?.Name}...", async () => { await ConnectSelectedAsync(); await stick.SaveSettingsAsync(); return "Settings saved on the Trickstick."; });
        Row("", save);
        grid.Controls.Add(new Label
        {
            Text = "Changes take effect right away, but the Trickstick forgets them when it's turned off unless you save them. " +
                "If you don't like a change, turn it off and on again.\n\n" +
                "The Trickstick can't report its current settings, so these controls may not match it until you change them.",
            AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new(560, 0), Margin = new(3, 12, 3, 3)
        }, 0, row);
        grid.SetColumnSpan(grid.GetControlFromPosition(0, row)!, 3);
        settingsPage.Controls.Add(grid);
    }

    void OpenPicture()
    {
        using var dialog = new OpenFileDialog { Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|All files|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK) LoadPicture(dialog.FileName);
    }

    public void LoadPicture(string path)
    {
        try { crop.Picture = StickImage.Load(path); crop.Cursor = Cursors.SizeAll; Say($"Opened {Path.GetFileName(path)}."); }
        catch (Exception e) when (e is ArgumentException or OutOfMemoryException or IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
        {
            MessageBox.Show(this, "That file couldn't be opened as a picture. Try a JPG, PNG, BMP or GIF.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    void LoadThumbnails()
    {
        thumbs.Images.Clear(); pictures.Items.Clear();
        for (int n = 1; n <= StickImage.PictureCount; n++)
        {
            thumbs.Images.Add(Thumbnail(n));
            pictures.Items.Add(new ListViewItem(LabelFor(n), n - 1));
        }
    }

    string LabelFor(int n) => sent.About(n).State switch
    {
        PlaceState.Read => $"{n} (read)", PlaceState.MayBeIncomplete => $"{n} (incomplete?)",
        PlaceState.Empty => $"{n} (empty)", _ => $"{n}"
    };

    Bitmap Thumbnail(int n)
    {
        var thumb = new Bitmap(80, 64);
        using var g = Graphics.FromImage(thumb);
        g.Clear(Color.Gainsboro);
        using var image = sent.Get(n);
        if (image != null) g.DrawImage(image, 0, 0, 80, 64);
        return thumb;
    }

    int SelectedPicture => pictures.SelectedIndices.Count == 1 ? pictures.SelectedIndices[0] + 1 : 0;

    async Task SendPictureAsync()
    {
        int n = SelectedPicture;
        if (n == 0 || crop.Picture == null) return;
        using var image = crop.Render();
        await RunAsync($"Connecting to {Selected?.Name}...", async () =>
        {
            await ConnectSelectedAsync();
            Say($"Sending picture {n}. This takes about a minute. Keep the Trickstick close and still.");
            uploading = true;
            try
            {
                sent.Forget(n); ShowThumbnail(n);
                string name = await stick.UploadAsync(StickImage.Encode(image), StickImage.SlotFor(n), new Progress<int>(p => progress.Value = p));
                sent.Save(n, image, PlaceState.Sent, name); ShowThumbnail(n);
            }
            finally { uploading = false; progress.Value = 0; }
            return $"Picture {n} sent. Wave the Trickstick to see it!";
        });
    }

    /// <summary>Reads one place and updates the list. Returns a description of what was found.</summary>
    async Task<string> ReadPlaceAsync(int n)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { await ConnectSelectedAsync(); return await TryReadPlaceAsync(n); }
            catch (StickException) when (attempt < 3) { Say($"Lost the connection while reading place {n}. Trying again..."); }   // reading is safe to repeat
        }
    }

    async Task<string> TryReadPlaceAsync(int n)
    {
        byte slot = StickImage.SlotFor(n);
        byte[] first = await stick.ReadBlockAsync(slot, new Progress<int>(p => progress.Value = p / 2));
        if (StoredPicture.IsEmpty(first)) { sent.MarkEmpty(n); ShowThumbnail(n); return $"Place {n} is empty."; }

        string name = StoredPicture.NameOf(first);
        using (var copy = sent.Get(n))
            if (copy != null && sent.About(n).Name == name) return $"Picture {n} matches the copy on this PC.";

        byte[] second = await stick.ReadBlockAsync((byte)(slot + 1), new Progress<int>(p => progress.Value = 50 + p / 2));
        var (image, mayBeIncomplete) = StoredPicture.Decode(first, second);
        using (image) sent.Save(n, image, mayBeIncomplete ? PlaceState.MayBeIncomplete : PlaceState.Read, name);
        ShowThumbnail(n);
        return mayBeIncomplete ? $"Picture {n} read. Its left edge is blank or white, so it may not have been sent completely."
            : $"Picture {n} read. A strip near the middle was filled in, because the Trickstick can't send it.";
    }

    async Task ReadPictureAsync()
    {
        int n = SelectedPicture;
        if (n == 0) return;
        await RunAsync($"Connecting to {Selected?.Name}...", async () =>
        {
            await ConnectSelectedAsync();
            Say($"Reading picture {n}. This takes up to a minute. Keep the Trickstick close and still.");
            try { return await ReadPlaceAsync(n); }
            finally { progress.Value = 0; }
        });
    }

    async Task ReadAllAsync()
    {
        if (readingAll) { stopReading = true; readAll.Enabled = false; Say("Stopping after this picture..."); return; }
        if (busy || MessageBox.Show(this, "This checks all 50 places and takes 25 to 50 minutes. Reading doesn't change anything on the Trickstick. " +
                "You can stop at any time and keep what has been read.\n\nStart now?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        await RunAsync($"Connecting to {Selected?.Name}...", async () =>
        {
            await ConnectSelectedAsync();
            readingAll = true; stopReading = false; UpdateButtons();
            int n = 1;
            try
            {
                for (; n <= StickImage.PictureCount && !stopReading; n++)
                {
                    Say($"Reading place {n} of {StickImage.PictureCount}. Keep the Trickstick close and still.");
                    await ReadPlaceAsync(n);
                }
            }
            catch (StickException e) { throw new StickException($"Stopped at place {n}. {e.Message}"); }
            finally { readingAll = false; progress.Value = 0; }
            return stopReading ? $"Stopped. Places 1 to {n - 1} have been checked." : "All 50 places have been checked.";
        });
    }

    void SavePicture()
    {
        int n = SelectedPicture;
        using var image = n == 0 ? null : sent.Get(n);
        if (image == null) return;
        using var dialog = new SaveFileDialog { Filter = "PNG picture|*.png", FileName = $"Trickstick picture {n}.png" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { image.Save(dialog.FileName, System.Drawing.Imaging.ImageFormat.Png); Say($"Saved picture {n} to {dialog.FileName}."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
        { MessageBox.Show(this, "The picture couldn't be saved there. Try another folder.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    void ShowThumbnail(int n) { using var t = Thumbnail(n); thumbs.Images[n - 1] = t; pictures.Items[n - 1].Text = LabelFor(n); pictures.RedrawItems(n - 1, n - 1, false); }

    Task SettingAsync(string done, params byte[] command) =>
        RunAsync($"Connecting to {Selected?.Name}...", async () => { await ConnectSelectedAsync(); await stick.SendAsync(command); return done; });

    async Task RunAsync(string starting, Func<Task<string>> work, bool always = false)
    {
        if (busy) return;
        busy = true; UpdateButtons();
        if (always || !stick.IsConnected) Say(starting);
        try { Say(await work()); }
        catch (Exception e)
        {
            Say(e is StickException ? e.Message : "Something went wrong: " + e.Message);
        }
        finally { busy = false; UpdateButtons(); }
    }

    void Say(string text) => status.Text = text;

    void UpdateButtons()
    {
        bool here = Selected != null;
        find.Enabled = sticks.Enabled = !busy;
        link.Text = !here ? "" : stick.IsConnected && stick.Current == Selected ? "Connected" : "Not connected";
        link.ForeColor = link.Text == "Connected" ? Color.Green : SystemColors.GrayText;
        send.Enabled = !busy && here && crop.Picture != null && SelectedPicture > 0;
        read.Enabled = !busy && here && SelectedPicture > 0;
        readAll.Enabled = here && (!busy || readingAll); readAll.Text = readingAll ? "Stop" : "Read all";
        savePicture.Enabled = !busy && here && SelectedPicture > 0 && sent.About(SelectedPicture).State is (PlaceState.Sent or PlaceState.Read or PlaceState.MayBeIncomplete);
        settingsPage.Enabled = !busy && here; pictures.Enabled = !busy && here;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (uploading && e.CloseReason == CloseReason.UserClosing && MessageBox.Show(this,
            "A picture is still being sent. If you close now, that picture will be damaged. Close anyway?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            e.Cancel = true;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { stick.Dispose(); thumbs.Dispose(); hints.Dispose(); }
        base.Dispose(disposing);
    }
}
