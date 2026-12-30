using System.Collections.Concurrent;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading.Channels;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;

namespace TrickstickLoader;

public sealed class StickException(string message) : Exception(message);

/// <summary>One Trickstick, identified by its Bluetooth address.</summary>
public sealed record StickInfo(ulong Address, string Name)
{
    public string Key => Address.ToString("X12");
    public override string ToString() => Name;
}

/// <summary>Bluetooth LE connection to a Trickstick. See PROTOCOL.md.</summary>
public sealed class StickClient : IDisposable
{
    static readonly Guid ServiceId = new("49535343-fe7d-4ae5-8fa9-9fafd205e455");
    static readonly Guid CharacteristicId = new("49535343-1e4d-4bd9-ba61-23c647249616");
    const int PacketSize = 64;

    readonly SemaphoreSlim gate = new(1, 1);
    readonly Channel<string> replies = Channel.CreateUnbounded<string>();
    BluetoothLEDevice? device;
    GattSession? session;
    GattDeviceService? service;
    GattCharacteristic? characteristic;

    /// <summary>The Trickstick we are connected to, or were last.</summary>
    public StickInfo? Current { get; private set; }
    /// <summary>
    /// Set once the link has dropped or failed. Windows may reconnect by itself, but the stick has then
    /// forgotten our notification setup, so the old connection must not be used again.
    /// </summary>
    volatile bool broken;

    public bool IsConnected => !broken && characteristic != null && device?.ConnectionStatus == BluetoothConnectionStatus.Connected;

    /// <summary>Raised on a background thread when the link drops.</summary>
    public event Action? Disconnected;

    const string HowToTurnOn = "With it off, hold the bottom button (nearest the grip), then press the top button too. The blue light should come on.";

    /// <summary>Finds every Trickstick in range. Waits up to 30 seconds for the first, then a little longer for others.</summary>
    public async Task<List<StickInfo>> FindAllAsync()
    {
        await gate.WaitAsync();
        try
        {
            await CheckBluetoothAsync();
            var found = new ConcurrentDictionary<ulong, StickInfo>();
            if (IsConnected) found[Current!.Address] = Current;   // a connected stick stops advertising
            var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!found.IsEmpty) first.SetResult();
            using (Watch(stick => { found[stick.Address] = stick; first.TrySetResult(); }))
            {
                try { await first.Task.WaitAsync(TimeSpan.FromSeconds(30)); }
                catch (TimeoutException) { throw new StickException("Couldn't find a Trickstick. " + HowToTurnOn); }
                await Task.Delay(4000);
            }
            return [.. found.Values.OrderBy(s => s.Name)];
        }
        finally { gate.Release(); }
    }

    /// <summary>Connects to one particular Trickstick, never a different one.</summary>
    public async Task ConnectAsync(StickInfo stick)
    {
        await gate.WaitAsync();
        try
        {
            if (IsConnected && Current!.Address == stick.Address) return;
            Close();
            await CheckBluetoothAsync();
            var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using (Watch(s => { if (s.Address == stick.Address) seen.TrySetResult(); }))
            {
                try { await seen.Task.WaitAsync(TimeSpan.FromSeconds(30)); }
                catch (TimeoutException) { throw new StickException($"Couldn't find {stick.Name}. " + HowToTurnOn); }
            }
            Current = stick;
            for (int attempt = 1; ; attempt++)
            {
                try { await OpenAsync(stick.Address); return; }
                catch (Exception e) when (e is StickException or TimeoutException
                                          or System.Runtime.InteropServices.COMException)
                {
                    Log($"connect attempt {attempt} failed: {e.GetType().Name} {e.Message}");
                    Close();
                    if (attempt >= 3) throw new StickException($"Found {stick.Name}, but couldn't connect to it. Move it closer to the PC and try again.");
                    await Task.Delay(1000);
                }
            }
        }
        catch { Close(); throw; }
        finally { gate.Release(); }
    }

    static async Task CheckBluetoothAsync()
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync();
        if (adapter is null || !adapter.IsLowEnergySupported)
            throw new StickException("This PC doesn't have Bluetooth Low Energy.");
        var radio = await adapter.GetRadioAsync();
        if (radio is null || radio.State != Windows.Devices.Radios.RadioState.On)
            throw new StickException("Bluetooth is turned off on this PC. Turn it on in Windows Settings and try again.");
    }

    sealed class Watcher(BluetoothLEAdvertisementWatcher watcher) : IDisposable { public void Dispose() => watcher.Stop(); }

    /// <summary>Reports each Trickstick heard, on a background thread, until disposed.</summary>
    static Watcher Watch(Action<StickInfo> heard)
    {
        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        watcher.Received += (_, e) =>
        {
            string name = e.Advertisement.LocalName;
            if (name.Contains("TRICKSTICK", StringComparison.OrdinalIgnoreCase)) heard(new(e.BluetoothAddress, name));
        };
        watcher.Start();
        return new(watcher);
    }

    async Task OpenAsync(ulong address)
    {
        var limit = TimeSpan.FromSeconds(20);
        device = await BluetoothLEDevice.FromBluetoothAddressAsync(address).AsTask().WaitAsync(limit)
            ?? throw new StickException("The Trickstick went out of range.");
        session = await GattSession.FromDeviceIdAsync(device.BluetoothDeviceId).AsTask().WaitAsync(limit);
        session.MaintainConnection = true;

        var services = await device.GetGattServicesForUuidAsync(ServiceId, BluetoothCacheMode.Uncached).AsTask().WaitAsync(limit);
        if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0)
            throw new StickException("The Trickstick didn't answer.");
        service = services.Services[0];

        var found = await service.GetCharacteristicsForUuidAsync(CharacteristicId, BluetoothCacheMode.Uncached).AsTask().WaitAsync(limit);
        if (found.Status != GattCommunicationStatus.Success || found.Characteristics.Count == 0)
            throw new StickException("The Trickstick didn't answer.");
        var c = found.Characteristics[0];
        c.ValueChanged += OnReply;
        var status = await c.WriteClientCharacteristicConfigurationDescriptorAsync(
            GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask().WaitAsync(limit);
        if (status != GattCommunicationStatus.Success)
            throw new StickException("The Trickstick didn't answer.");
        characteristic = c;
        broken = false;
        device.ConnectionStatusChanged += OnStatusChanged;
        Log($"connected to {device.Name}, packet size {session.MaxPduSize}");
        await Task.Delay(500);
    }

    void OnReply(GattCharacteristic sender, GattValueChangedEventArgs e) =>
        replies.Writer.TryWrite(Encoding.Latin1.GetString(e.CharacteristicValue.ToArray()));

    void OnStatusChanged(BluetoothLEDevice sender, object args)
    {
        if (sender.ConnectionStatus != BluetoothConnectionStatus.Disconnected) return;
        broken = true; Log("link dropped"); Disconnected?.Invoke();
    }

    async Task WriteAsync(byte[] data)
    {
        var lost = new StickException("The connection to the Trickstick was lost.");
        if (!IsConnected) { broken = true; throw lost; }
        try
        {
            var result = await characteristic!.WriteValueWithResultAsync(data.AsBuffer(), GattWriteOption.WriteWithResponse)
                .AsTask().WaitAsync(TimeSpan.FromSeconds(15));
            if (result.Status == GattCommunicationStatus.Success) return;
            Log($"write failed: {result.Status} {result.ProtocolError}");
        }
        catch (Exception e) { Log("write failed: " + e.GetType().Name + " " + e.Message); }
        broken = true;
        throw lost;
    }

    async Task<bool> WaitForAsync(TimeSpan timeout, params string[] tokens)
    {
        using var cancel = new CancellationTokenSource(timeout);
        string text = "";
        try
        {
            while (true)
            {
                text += await replies.Reader.ReadAsync(cancel.Token);
                if (tokens.Any(text.Contains)) return true;
            }
        }
        catch (OperationCanceledException) { return false; }
    }

    static readonly string LogFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrickstickLoader", "log.txt");

    /// <summary>Keeps a small connection log on this PC to help work out problems.</summary>
    static void Log(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 200_000) File.Delete(LogFile);
            File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.f} {text}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    void ClearReplies() { while (replies.Reader.TryRead(out _)) { } }

    /// <summary>Sends one settings command.</summary>
    public async Task SendAsync(params byte[] command)
    {
        await gate.WaitAsync();
        try { await WriteAsync(command); }
        finally { gate.Release(); }
    }

    /// <summary>Saves the current settings so they survive a restart. The stick confirms with OK.</summary>
    public async Task SaveSettingsAsync()
    {
        await gate.WaitAsync();
        try
        {
            ClearReplies();
            await WriteAsync([(byte)'S']);
            if (!await WaitForAsync(TimeSpan.FromSeconds(5), "OK"))
                throw new StickException("The Trickstick didn't confirm that it saved the settings. Please try again.");
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Reads one 64 KB block. The wand sends only the first 61,440 bytes of it. A picture uses blocks slot and slot + 1.
    /// This command was never used by the original app.
    /// </summary>
    public async Task<byte[]> ReadBlockAsync(byte block, IProgress<int> progress)
    {
        await gate.WaitAsync();
        try
        {
            foreach (byte b in new byte[] { (byte)'|', (byte)'S', (byte)'A', block })
            {
                await WriteAsync([b]);
                await Task.Delay(1000);
            }
            ClearReplies();
            await WriteAsync([(byte)'R']);
            var data = new List<byte>(StoredPicture.ReadLength);
            while (data.Count < StoredPicture.ReadLength)
            {
                using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try { data.AddRange(Encoding.Latin1.GetBytes(await replies.Reader.ReadAsync(cancel.Token))); }
                catch (OperationCanceledException) { broken = true; Log($"read stopped at {data.Count} bytes"); throw new StickException("The Trickstick stopped sending. Move it closer to the PC and try again."); }
                progress.Report(Math.Min(100, data.Count * 100 / StoredPicture.ReadLength));
            }
            return [.. data];
        }
        finally { gate.Release(); }
    }

    /// <summary>Replaces the picture in a slot. Progress is 0 to 100. Returns the name stored with it.</summary>
    public async Task<string> UploadAsync(byte[] image, byte slot, IProgress<int> progress)
    {
        if (image.Length != StickImage.ByteCount) throw new ArgumentException("Wrong picture size.");
        if (slot > 98 || slot % 2 != 0) throw new ArgumentOutOfRangeException(nameof(slot));
        await gate.WaitAsync();
        try
        {
            if (session!.MaxPduSize < PacketSize + 3)
                throw new StickException("This PC's Bluetooth connection only allows very small packets, so the picture can't be sent.");
            foreach (byte b in new byte[] { (byte)'|', (byte)'S', (byte)'A', slot })
            {
                await WriteAsync([b]);
                await Task.Delay(1000);
            }
            ClearReplies();
            await WriteAsync([(byte)'E']);
            if (!await WaitForAsync(TimeSpan.FromSeconds(30), "OK", ":"))
                throw new StickException("The Trickstick didn't get ready for the picture. Turn it off, turn Bluetooth mode back on, and try again.");
            await Task.Delay(500);
            ClearReplies();
            await WriteAsync([(byte)'W']);
            if (!await WaitForAsync(TimeSpan.FromSeconds(10), "OK", ":"))
                throw new StickException("The Trickstick didn't accept the picture. Turn it off, turn Bluetooth mode back on, and try again.");
            string name = Guid.NewGuid().ToString("N")[..16];
            await WriteAsync(Encoding.ASCII.GetBytes(name));
            ClearReplies();
            for (int i = 0; i < image.Length; i += PacketSize)
            {
                await WriteAsync(image[i..(i + PacketSize)]);
                progress.Report((i + PacketSize) * 100 / image.Length);
            }
            if (!await WaitForAsync(TimeSpan.FromSeconds(20), "Upload Complete"))
                throw new StickException("The whole picture was sent, but the Trickstick didn't confirm it. Please send it again.");
            return name;
        }
        finally { gate.Release(); }
    }

    void Close()
    {
        if (characteristic != null) characteristic.ValueChanged -= OnReply;
        if (device != null) device.ConnectionStatusChanged -= OnStatusChanged;
        characteristic = null;
        service?.Dispose(); service = null;
        session?.Dispose(); session = null;
        device?.Dispose(); device = null;
    }

    public void Dispose() => Close();
}
