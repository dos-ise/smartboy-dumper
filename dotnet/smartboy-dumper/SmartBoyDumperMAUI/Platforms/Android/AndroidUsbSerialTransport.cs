using Android.Hardware.Usb;
using Anotherlab.UsbSerialForAndroid.Driver;
using smartboy_dumper;

namespace SmartBoyDumperMAUI.Platforms.Android;

public sealed class AndroidGbxCartTransport : ICancellableByteTransport, ITimeoutByteTransport
{
    private readonly UsbDeviceConnection _connection;
    private readonly UsbSerialPort _port;
    private readonly byte[] _chunk = new byte[64];
    private byte[] _buffer = Array.Empty<byte>();
    private int _bufferPosition;
    private volatile bool _cancelled;
    private readonly object _transportLock = new();

    public AndroidGbxCartTransport(UsbManager manager, UsbDevice device)
    {
        if (!UsbPermissionHelper.IsGbxCart(device))
            throw new SmartboyException("Das USB-Gerät ist kein unterstütztes GBxCart RW.");

        var table = new ProbeTable();
        table.AddProduct(device.VendorId, device.ProductId, typeof(Ch34xSerialDriver));
        var driver = new UsbSerialProber(table).ProbeDevice(device)
            ?? throw new SmartboyException("Kein CH340-Serielltreiber für das GBxCart gefunden.");

        _connection = manager.OpenDevice(driver.Device)
            ?? throw new SmartboyException("Die USB-Verbindung zum GBxCart konnte nicht geöffnet werden.");
        _port = driver.Ports[0];
        _port.Open(_connection);
        _port.SetParameters(1_000_000, UsbSerialPort.DATABITS_8, StopBits.One, Parity.None);
    }

    public void Cancel() => _cancelled = true;

    public byte ReadByte() => ReadByte(5000);

    public byte ReadByte(int timeoutMs)
    {
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (timeout.ElapsedMilliseconds < timeoutMs)
        {
            if (_cancelled) throw new OperationCanceledException("GBxCart transfer cancelled.");
            lock (_transportLock)
            {
                if (_bufferPosition < _buffer.Length) return _buffer[_bufferPosition++];
            }

            int count;
            try { count = _port.Read(_chunk, (int)Math.Min(250, timeoutMs - timeout.ElapsedMilliseconds)); }
            catch (Java.Lang.Exception ex) { throw new SmartboyException($"USB-Verbindung zum GBxCart verloren: {ex.Message}"); }
            if (count <= 0) continue;
            lock (_transportLock)
            {
                _buffer = _chunk.AsSpan(0, count).ToArray();
                _bufferPosition = 0;
            }
        }
        throw new SmartboyException("Zeitüberschreitung beim Warten auf eine Antwort des GBxCart.");
    }

    public void WriteBytes(byte[] data)
    {
        if (_cancelled) throw new OperationCanceledException("GBxCart transfer cancelled.");
        try { _port.Write(data, 3000); }
        catch (Java.Lang.Exception ex) { throw new SmartboyException($"Schreiben zum GBxCart fehlgeschlagen: {ex.Message}"); }
    }

    public void Dispose()
    {
        _cancelled = true;
        lock (_transportLock)
        {
            try { _port.Close(); } catch { }
            try { _connection.Close(); } catch { }
        }
    }
}
