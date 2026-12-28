using System.Buffers.Binary;
using System.Text;

namespace smartboy_dumper;

public sealed class GbxCartDumper : ICartridgeDumper
{
    private const int BankSize = 0x4000;
    private const int SafeReadSize = 64;
    private static readonly TimeSpan CartridgeDetectTimeout = TimeSpan.FromSeconds(30);

    private const byte QueryFirmware = 0xA1;
    private const byte SetModeDmg = 0xA3;
    private const byte SetVoltage5V = 0xA5;
    private const byte SetVariableCommand = 0xA6;
    private const byte DmgCartRead = 0xB1;
    private const byte DmgCartWrite = 0xB2;
    private const byte DmgMbcReset = 0xB4;
    private const byte CartPowerOn = 0xF2;
    private const byte QueryCartPower = 0xF4;
    private const byte QueryPcbVersion = 0x68;
    private const byte QueryOriginalFirmware = 0x56;

    private readonly IByteTransport _transport;
    private readonly string _outputDirectory;
    private bool _disposed;
    private bool _cartPowerControl;
    private int _firmwareVersion;
    private int _readMethod = 1;
    private int _lastReportedPercent = -1;
    private int _progressDone;
    private int _progressTotal;

    private enum Mapper { None, Mbc1, Mbc2, Mbc3, Mbc5 }

    private sealed record Cartridge(string Title, bool IsColor, byte Type, Mapper Mapper, int RomSize, int RamSize, bool HasBattery);

    public event EventHandler<string>? LogMessage;
    public event EventHandler<string>? RomNameDetected;
    public event EventHandler<int>? RomSizeDetected;
    public event EventHandler<int>? DumpProgressChanged;
    public event EventHandler<string>? DumpCompleted;
    public event EventHandler? CartridgeAwaited;
    public event EventHandler<string>? SaveCompleted;

    public GbxCartDumper(IByteTransport transport, string outputDirectory)
    {
        _transport = transport;
        _outputDirectory = outputDirectory;
        Directory.CreateDirectory(_outputDirectory);
    }

    public void Run()
    {
        Identify();
        ConfigureGameBoyMode();
        CartridgeAwaited?.Invoke(this, EventArgs.Empty);
        var detectDeadline = DateTime.UtcNow + CartridgeDetectTimeout;
        byte[] header;
        do
        {
            header = ReadRom(0, 0x180);
            if (!header.All(value => value == 0x00) && !header.All(value => value == 0xFF))
                break;
            if (DateTime.UtcNow >= detectDeadline)
                throw new SmartboyException("Keine Cartridge erkannt. Bitte einsetzen und erneut starten.");
            Thread.Sleep(250);
        } while (true);
        var cartridge = ParseHeader(header);

        LogMessage?.Invoke(this, $"{DeviceLabel}: {cartridge.Title} ({cartridge.RomSize / 1024} KB, {MapperLabel(cartridge.Type)}).");
        RomNameDetected?.Invoke(this, cartridge.Title);
        RomSizeDetected?.Invoke(this, cartridge.RomSize);

        var rom = DumpRom(cartridge);
        var extension = cartridge.IsColor ? ".gbc" : ".gb";
        var fileName = MakeSafeFileName(cartridge.Title) + extension;
        var romPath = Path.Combine(_outputDirectory, fileName);
        File.WriteAllBytes(romPath, rom);
        LogMessage?.Invoke(this, $"ROM gespeichert: {romPath}");

        if (cartridge.HasBattery && cartridge.RamSize > 0)
        {
            var savePath = Path.ChangeExtension(romPath, ".sav");
            _progressDone = 0;
            _progressTotal = cartridge.RamSize;
            _lastReportedPercent = -1;
            var save = ReadSave(cartridge);
            File.WriteAllBytes(savePath, save);
            SaveCompleted?.Invoke(this, savePath);
            LogMessage?.Invoke(this, $"Spielstand gespeichert: {savePath} ({save.Length} Bytes)");
        }
        else
        {
            LogMessage?.Invoke(this, "Kein batteriegepufferter Spielstand im Cartridge-Header angegeben.");
        }

        DumpCompleted?.Invoke(this, romPath);
    }

    private string DeviceLabel { get; set; } = "GBxCart RW";

    private void Identify()
    {
        _transport.WriteBytes(new[] { QueryPcbVersion });
        int pcb = ReadByte(400);
        _transport.WriteBytes(new[] { QueryOriginalFirmware });
        int originalFirmware = ReadByte(400);
        if (pcb >= 5 && originalFirmware == 0)
            throw new SmartboyException("Das USB-Gerät hat sich nicht als GBxCart RW ausgewiesen.");
        if (pcb < 5 && originalFirmware > 0)
            throw new SmartboyException("Die GBxCart-Firmware ist zu alt. Bitte mit FlashGBX aktualisieren.");

        _transport.WriteBytes(new[] { QueryFirmware });
        int responseSize = ReadByte(500);
        if (responseSize != 8)
            throw new SmartboyException("Unerwartete Firmware-Antwort vom GBxCart.");
        var response = ReadBytes(responseSize);
        string firmwareId = ((char)response[0]).ToString();
        _firmwareVersion = BinaryPrimitives.ReadUInt16BigEndian(response.AsSpan(1, 2));
        int pcbVersion = response[3];
        if (firmwareId != "L" || _firmwareVersion < 12)
            throw new SmartboyException($"Nicht unterstützte GBxCart-Firmware {firmwareId}{_firmwareVersion}. Benötigt wird FlashGBX-Firmware L12 oder neuer.");

        int nameLength = ReadByte(500);
        if (nameLength > 0)
        {
            string deviceName = Encoding.UTF8.GetString(ReadBytes(nameLength)).Trim('\0', ' ', '\r', '\n');
            if (!string.IsNullOrWhiteSpace(deviceName)) DeviceLabel = deviceName;
        }
        _cartPowerControl = (ReadByte(500) & 1) != 0;
        _ = ReadByte(500); // bootloader-reset status
        LogMessage?.Invoke(this, $"Verbunden: {DeviceLabel}, Firmware {firmwareId}{_firmwareVersion}, PCB {pcbVersion}.");
    }

    private void ConfigureGameBoyMode()
    {
        Command(SetModeDmg);
        Command(SetVoltage5V);
        SetVariable(1, 0x0B, _readMethod);
        SetVariable(1, 0x00, 1); // DMG mode
        SetVariable(4, 0x00, 0); // cartridge address

        if (_cartPowerControl)
        {
            _transport.WriteBytes(new[] { QueryCartPower });
            int alreadyOn = ReadByte(500);
            if (alreadyOn == 0)
            {
                _transport.WriteBytes(new[] { CartPowerOn });
                Thread.Sleep(500);
                var status = new byte[1];
                try { status[0] = (byte)ReadByte(1500); }
                catch (SmartboyException) { }
                if (status[0] is not (1 or 3))
                {
                    _transport.WriteBytes(new[] { QueryCartPower });
                    if (ReadByte(500) == 0)
                        throw new SmartboyException("Das GBxCart konnte die Cartridge nicht mit Strom versorgen.");
                }
            }
        }

        Command(DmgMbcReset);
    }

    private void Command(byte command)
    {
        _transport.WriteBytes(new[] { command });
        ExpectAck();
    }

    private void ExpectAck()
    {
        int ack = ReadByte(1500);
        if (ack is not (1 or 3))
            throw new SmartboyException($"Das GBxCart hat einen Fehler gemeldet (0x{ack:X2}).");
    }

    private void SetVariable(int size, int key, int value)
    {
        var command = new byte[10];
        command[0] = SetVariableCommand;
        command[1] = (byte)size;
        BinaryPrimitives.WriteUInt32BigEndian(command.AsSpan(2, 4), (uint)key);
        BinaryPrimitives.WriteUInt32BigEndian(command.AsSpan(6, 4), (uint)value);
        _transport.WriteBytes(command);
        ExpectAck();
    }

    private byte[] ReadRom(int address, int length, Action? prepare = null)
    {
        var output = new byte[length];
        int done = 0;
        while (done < length)
        {
            int chunk = Math.Min(SafeReadSize, length - done);
            SetVariable(2, 0x00, chunk); // transfer size
            if (done == 0) prepare?.Invoke();
            SetVariable(4, 0x00, address + done);
            SetVariable(1, 0x01, 1); // DMG ROM access
            _transport.WriteBytes(new[] { DmgCartRead });
            var data = ReadBytes(chunk);
            Buffer.BlockCopy(data, 0, output, done, chunk);
            done += chunk;
            ReportProgress(chunk);
        }
        return output;
    }

    private void CartWrite(int address, int value)
    {
        var command = new byte[6];
        command[0] = DmgCartWrite;
        BinaryPrimitives.WriteUInt32BigEndian(command.AsSpan(1, 4), (uint)address);
        command[5] = (byte)value;
        _transport.WriteBytes(command);
        ExpectAck();
    }

    private byte[] DumpRom(Cartridge cartridge)
    {
        var output = new byte[cartridge.RomSize];
        _progressDone = 0;
        _progressTotal = cartridge.RomSize;
        _lastReportedPercent = -1;
        int banks = cartridge.RomSize / BankSize;
        ReadBank(cartridge, 0, output);
        for (int bank = 1; bank < banks; bank++)
        {
            SelectRomBank(cartridge.Mapper, bank);
            int address = cartridge.Mapper == Mapper.Mbc1 && (bank & 0x1F) == 0 ? 0 : 0x4000;
            var data = ReadRom(address, BankSize, () => SelectRomBank(cartridge.Mapper, bank));
            Buffer.BlockCopy(data, 0, output, bank * BankSize, BankSize);
        }
        if (cartridge.Mapper == Mapper.Mbc1) CartWrite(0x6000, 0);
        return output;
    }

    private void ReadBank(Cartridge cartridge, int bank, byte[] output)
    {
        var data = ReadRom(0, BankSize);
        Buffer.BlockCopy(data, 0, output, bank * BankSize, BankSize);
    }

    private void SelectRomBank(Mapper mapper, int bank)
    {
        switch (mapper)
        {
            case Mapper.None: break;
            case Mapper.Mbc1:
                if ((bank & 0x1F) == 0)
                {
                    CartWrite(0x6000, 1);
                    CartWrite(0x4000, bank >> 5);
                    CartWrite(0x2000, 0);
                }
                else
                {
                    CartWrite(0x6000, 0);
                    CartWrite(0x4000, (bank >> 5) & 3);
                    CartWrite(0x2000, bank & 0x1F);
                }
                break;
            case Mapper.Mbc2: CartWrite(0x2100, bank & 0x0F); break;
            case Mapper.Mbc3: CartWrite(0x2000, (bank & 0x7F) == 0 ? 1 : bank & 0x7F); break;
            case Mapper.Mbc5:
                CartWrite(0x2000, bank & 0xFF);
                CartWrite(0x3000, (bank >> 8) & 1);
                break;
        }
    }

    private byte[] ReadSave(Cartridge cartridge)
    {
        var output = new byte[cartridge.RamSize];
        CartWrite(0, 0x0A); // enable RAM
        int banks = Math.Max(1, (cartridge.RamSize + 0x1FFF) / 0x2000);
        if (cartridge.Mapper == Mapper.Mbc1 && banks > 1) CartWrite(0x6000, 1);
        try
        {
            for (int bank = 0; bank < banks; bank++)
            {
                if (cartridge.Mapper is Mapper.Mbc1 or Mapper.Mbc3 or Mapper.Mbc5)
                {
                    int bankNumber = cartridge.Mapper == Mapper.Mbc5 && cartridge.Type is >= 0x1C and <= 0x1E
                        ? bank & 0x07
                        : bank & 0x0F;
                    CartWrite(0x4000, bankNumber);
                }
                int bankSize = Math.Min(0x2000, cartridge.RamSize - bank * 0x2000);
                var data = ReadRam(0, bankSize);
                Buffer.BlockCopy(data, 0, output, bank * 0x2000, bankSize);
            }
        }
        finally
        {
            try { SetVariable(1, 0x08, 0); }
            finally { CartWrite(0, 0x00); } // disable RAM; this is not a save write
        }
        return output;
    }

    private byte[] ReadRam(int offset, int length)
    {
        var output = new byte[length];
        int done = 0;
        while (done < length)
        {
            int chunk = Math.Min(SafeReadSize, length - done);
            SetVariable(2, 0x00, chunk);
            SetVariable(4, 0x00, 0xA000 + offset + done);
            SetVariable(1, 0x01, 3); // DMG SRAM read
            SetVariable(1, 0x08, 1); // CS pulse
            _transport.WriteBytes(new[] { DmgCartRead });
            var data = ReadBytes(chunk);
            Buffer.BlockCopy(data, 0, output, done, chunk);
            done += chunk;
            _progressDone += chunk;
            int percent = _progressDone * 100 / _progressTotal;
            if (percent != _lastReportedPercent)
            {
                _lastReportedPercent = percent;
                DumpProgressChanged?.Invoke(this, percent);
            }
        }
        SetVariable(1, 0x08, 0);
        return output;
    }

    private static Cartridge ParseHeader(byte[] header)
    {
        int type = header[0x147];
        int romCode = header[0x148];
        int ramCode = header[0x149];
        int romBanks = romCode switch
        {
            <= 8 => 2 << romCode,
            0x52 => 72,
            0x53 => 80,
            0x54 => 96,
            _ => throw new SmartboyException($"Unbekannte GB-ROM-Größe im Header (0x{romCode:X2}).")
        };
        Mapper mapper = type switch
        {
            0x00 or 0x08 or 0x09 => Mapper.None,
            0x01 or 0x02 or 0x03 => Mapper.Mbc1,
            0x05 or 0x06 => Mapper.Mbc2,
            0x0F or 0x10 or 0x11 or 0x12 or 0x13 => Mapper.Mbc3,
            >= 0x19 and <= 0x1E => Mapper.Mbc5,
            _ => throw new SmartboyException($"Der Cartridge-Typ {MapperLabel(type)} wird noch nicht unterstützt.")
        };
        int ramSize = mapper == Mapper.Mbc2 ? 512 : ramCode switch
        {
            0 => 0,
            1 => 0x800,
            2 => 0x2000,
            3 => 0x8000,
            4 => 0x20000,
            5 => 0x10000,
            _ => throw new SmartboyException($"Unbekannte GB-RAM-Größe im Header (0x{ramCode:X2}).")
        };
        bool battery = type is 0x03 or 0x06 or 0x09 or 0x0F or 0x10 or 0x13 or 0x1B or 0x1E;
        int titleLength = header[0x143] is 0x80 or 0xC0 ? 15 : 16;
        string title = Encoding.ASCII.GetString(header, 0x134, titleLength).TrimEnd('\0', ' ');
        title = new string(title.Where(c => c >= 0x20 && c < 0x7F).ToArray()).Trim();
        if (title.Length == 0) title = "Game Boy ROM";
        bool isColor = header[0x143] is 0x80 or 0xC0;
        return new Cartridge(title, isColor, (byte)type, mapper, romBanks * BankSize, battery ? ramSize : 0, battery);
    }

    private static string MapperLabel(int type) => type switch
    {
        0x00 => "ROM", 0x01 or 0x02 or 0x03 => "MBC1", 0x05 or 0x06 => "MBC2",
        0x08 or 0x09 => "ROM+RAM", 0x0F or 0x10 or 0x11 or 0x12 or 0x13 => "MBC3",
        >= 0x19 and <= 0x1E => "MBC5", _ => $"Mapper 0x{type:X2}"
    };

    private static string MakeSafeFileName(string name)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
        return string.IsNullOrWhiteSpace(name) ? "Game Boy ROM" : name.Trim();
    }

    private void ReportProgress(int count)
    {
        _progressDone += count;
        if (_progressTotal <= 0) return;
        int percent = _progressDone * 100 / _progressTotal;
        if (percent == _lastReportedPercent) return;
        _lastReportedPercent = percent;
        DumpProgressChanged?.Invoke(this, percent);
    }

    private byte[] ReadBytes(int count)
    {
        var result = new byte[count];
        for (int i = 0; i < count; i++) result[i] = (byte)ReadByte(5000);
        return result;
    }

    private byte ReadByte(int timeoutMs)
    {
        try
        {
            return _transport is ITimeoutByteTransport timeoutTransport
                ? timeoutTransport.ReadByte(timeoutMs)
                : _transport.ReadByte();
        }
        catch (SmartboyException ex) { throw new SmartboyException($"GBxCart USB-Fehler: {ex.Message}"); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _transport.Dispose();
    }
}
