using System.IO.Compression;
using CoreBoy.controller;
using CoreBoy.cpu;
using CoreBoy.gpu;
using CoreBoy.memory.cart;
using CoreBoy.serial;
using CoreBoy.sound;

namespace CoreBoy.Tests.Mooneye;

public enum MooneyeResultKind
{
    Pass,
    Fail,
    Invalid,
    Timeout,
    Crash
}

public sealed record MooneyeResult(
    MooneyeResultKind Kind,
    int Ticks,
    int B,
    int C,
    int D,
    int E,
    int H,
    int L,
    string? Error = null,
    string? Serial = null,
    string? Screen = null)
{
    public bool Passed => Kind == MooneyeResultKind.Pass;

    public override string ToString() =>
        $"{Kind} after {Ticks} ticks (B={B}, C={C}, D={D}, E={E}, H={H}, L={L})" +
        (Error is null ? string.Empty : $": {Error}") +
        (string.IsNullOrEmpty(Serial) ? string.Empty : $"; serial={Serial}") +
        (string.IsNullOrEmpty(Screen) ? string.Empty : $"{Environment.NewLine}--- screen ---{Environment.NewLine}{Screen}");
}

internal sealed class RecordingSerialEndpoint : SerialEndpoint
{
    public List<byte> Bytes { get; } = [];

    public int transfer(int outgoing)
    {
        Bytes.Add((byte)outgoing);
        return 0;
    }
}

public enum MooneyeModel
{
    Dmg,
    Cgb,
    Skip
}

public sealed record MooneyeRom(string Name, byte[] Data, MooneyeModel Model);

public static class MooneyeSuite
{
    public const int MaxTicks = 50_000_000;

    private static readonly Lazy<Dictionary<string, byte[]>> RomCache = new(LoadRoms);

    public static IReadOnlyDictionary<string, byte[]> Roms => RomCache.Value;

    public static MooneyeModel GetModel(string name)
    {
        var fileName = Path.GetFileName(name);

        if (name.StartsWith("misc/", StringComparison.OrdinalIgnoreCase))
        {
            if (fileName.Contains("-A", StringComparison.OrdinalIgnoreCase) &&
                !fileName.Contains("cgb", StringComparison.OrdinalIgnoreCase) &&
                !fileName.Contains("-C", StringComparison.OrdinalIgnoreCase))
            {
                return MooneyeModel.Skip;
            }

            if (fileName.Contains("cgb", StringComparison.OrdinalIgnoreCase) ||
                fileName.Contains("-C", StringComparison.OrdinalIgnoreCase))
            {
                return MooneyeModel.Cgb;
            }

            return MooneyeModel.Dmg;
        }

        // -S / -SGB tests are Super Game Boy only; -GS also covers DMG/MGB.
        if (fileName.Contains("-S", StringComparison.OrdinalIgnoreCase) &&
            !fileName.Contains("-GS", StringComparison.OrdinalIgnoreCase))
        {
            return MooneyeModel.Skip;
        }

        if (fileName.Contains("-A", StringComparison.OrdinalIgnoreCase))
        {
            return MooneyeModel.Skip;
        }

        if (fileName.Contains("-C", StringComparison.OrdinalIgnoreCase) ||
            fileName.Contains("cgb", StringComparison.OrdinalIgnoreCase))
        {
            return MooneyeModel.Cgb;
        }

        return MooneyeModel.Dmg;
    }

    private static Dictionary<string, byte[]> LoadRoms()
    {
        var zipPath = Path.Combine(AppContext.BaseDirectory, "Mooneye", "mooneye-test-suite.zip");
        using var archive = ZipFile.OpenRead(zipPath);
        var result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            if (!entry.FullName.EndsWith(".gb", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using var stream = entry.Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            result[entry.FullName] = memory.ToArray();
        }

        return result;
    }
}

public static class MooneyeTestRunner
{
    private static readonly int[] PassValues = [3, 5, 8, 13, 21, 34];

    private static string FormatSerial(RecordingSerialEndpoint serial)
    {
        var bytes = serial.Bytes.TakeLast(64).ToArray();
        if (bytes.Length == 0)
        {
            return string.Empty;
        }

        var printable = new string(bytes
            .Select(b => b is >= 0x20 and < 0x7f ? (char)b : '.')
            .ToArray());
        return $"{Convert.ToHexString(bytes)} (\"{printable}\")";
    }

    private static string DumpScreen(Gameboy gameboy)
    {
        // Mooneye prints failure text into the 0x9800 tilemap, one ASCII code per tile.
        var lines = new List<string>();
        for (var row = 0; row < 18; row++)
        {
            var chars = new char[32];
            for (var col = 0; col < 32; col++)
            {
                var tile = gameboy.Mmu.GetByte(0x9800 + row * 32 + col);
                chars[col] = tile is >= 0x20 and < 0x7f ? (char)tile : ' ';
            }

            lines.Add(new string(chars).TrimEnd());
        }

        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return string.Join(Environment.NewLine, lines);
    }

    public static MooneyeResult Run(MooneyeRom rom)
    {
        var directory = Path.Combine(Path.GetTempPath(), "coreboy-mooneye", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var romPath = Path.Combine(directory, "test.gb");
        try
        {
            File.WriteAllBytes(romPath, rom.Data);
            var options = new GameboyOptions(romPath)
            {
                DisableBatterySaves = true,
                ForceDmg = rom.Model == MooneyeModel.Dmg,
                ForceCgb = rom.Model == MooneyeModel.Cgb
            };

            var cartridge = new Cartridge(options);
            var serial = new RecordingSerialEndpoint();
            var gameboy = new Gameboy(options, cartridge,
                new NullDisplay(), new NullController(), new NullSoundOutput(), serial);

            for (var tick = 0; tick < MooneyeSuite.MaxTicks; tick++)
            {
                gameboy.Tick();

                if (gameboy.Cpu.CurrentOpcode?.Value != 0x40 ||
                    gameboy.Cpu.State != State.OPCODE)
                {
                    continue;
                }

                var registers = gameboy.Cpu.Registers;
                var values = new[]
                {
                    registers.B, registers.C, registers.D,
                    registers.E, registers.H, registers.L
                };

                if (values.SequenceEqual(PassValues))
                {
                    return new MooneyeResult(MooneyeResultKind.Pass, tick + 1,
                        values[0], values[1], values[2], values[3], values[4], values[5]);
                }

                if (values.All(value => value == 0x42))
                {
                    var failTick = tick + 1;
                    // Keep running briefly so the failure path can emit its serial diagnostics.
                    for (var drain = 0; drain < 100_000; drain++)
                    {
                        gameboy.Tick();
                    }

                    return new MooneyeResult(MooneyeResultKind.Fail, failTick,
                        values[0], values[1], values[2], values[3], values[4], values[5],
                        Serial: FormatSerial(serial), Screen: DumpScreen(gameboy));
                }
            }

            var regs = gameboy.Cpu.Registers;
            return new MooneyeResult(MooneyeResultKind.Timeout, MooneyeSuite.MaxTicks,
                regs.B, regs.C, regs.D, regs.E, regs.H, regs.L,
                $"PC={regs.PC:X4}, state={gameboy.Cpu.State}", FormatSerial(serial));
        }
        catch (Exception ex)
        {
            return new MooneyeResult(MooneyeResultKind.Crash, 0, 0, 0, 0, 0, 0, 0,
                $"{ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch
            {
                // Best-effort cleanup of the temporary ROM directory.
            }
        }
    }
}
