using CoreBoy.controller;
using CoreBoy.gpu;
using CoreBoy.memory.cart;
using CoreBoy.serial;
using CoreBoy.sound;
using CoreBoy.state;

namespace CoreBoy.Tests;

public sealed class GameboySaveStateIntegrationTests : IDisposable
{
    private readonly string _rootDirectory = Path.Combine(Path.GetTempPath(), $"coreboy-state-{Guid.NewGuid():N}");
    private readonly string _directory;
    private readonly string _romPath;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _run;
    private readonly Gameboy _gameboy;

    public GameboySaveStateIntegrationTests()
    {
        _directory = Directory.CreateDirectory(_rootDirectory).FullName;
        _romPath = Path.Combine(_directory, "test.gb");
        var rom = new byte[0x8000];
        rom[0x100] = 0x00;
        rom[0x101] = 0xcb;
        rom[0x102] = 0x3c;
        rom[0x103] = 0x00;
        rom[0x134] = (byte)'T';
        rom[0x135] = (byte)'E';
        rom[0x136] = (byte)'S';
        rom[0x137] = (byte)'T';
        rom[0x143] = 0x80;
        rom[0x147] = 0x00;
        rom[0x148] = 0x00;
        rom[0x149] = 0x00;
        File.WriteAllBytes(_romPath, rom);
        _gameboy = CreateGameboyInstance();
        _run = Task.Run(() => _gameboy.Run(_stop.Token));
    }

    [Fact]
    public async Task QueuedCaptureAndRestoreRoundTrip()
    {
        await _gameboy.PauseAsync().WaitAsync(TimeSpan.FromSeconds(5));
        var state = await _gameboy.CaptureSaveStateAsync().WaitAsync(TimeSpan.FromSeconds(5));
        var parsed = SaveStateFile.Parse(state);
        Assert.Equal(32768, parsed.Header.RomSize);
        Assert.Equal(0x80, parsed.Header.CgbFlag);
        Assert.Equal("TEST", parsed.Header.Title);

        await _gameboy.RestoreSaveStateAsync(state).WaitAsync(TimeSpan.FromSeconds(5));
        await _gameboy.ResumeAsync().WaitAsync(TimeSpan.FromSeconds(5));

        var invalid = (byte[])state.Clone();
        invalid[100] ^= 0x80;
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await _gameboy.RestoreSaveStateAsync(invalid).WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task RejectsStateFromDifferentRom()
    {
        await _gameboy.PauseAsync().WaitAsync(TimeSpan.FromSeconds(5));
        var otherPath = Path.Combine(_directory, "other.gb");
        var otherRom = await File.ReadAllBytesAsync(_romPath);
        otherRom[0x135] ^= 1;
        await File.WriteAllBytesAsync(otherPath, otherRom);
        var other = new Gameboy(new GameboyOptions(otherPath), new Cartridge(new GameboyOptions(otherPath)),
            new NullDisplay(), new NullController(), new NullSoundOutput(), new NullSerialEndpoint());
        var otherRun = Task.Run(() => other.Run(_stop.Token));
        await Task.Delay(100);

        await other.PauseAsync().WaitAsync(TimeSpan.FromSeconds(5));
        var state = await other.CaptureSaveStateAsync().WaitAsync(TimeSpan.FromSeconds(5));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            _gameboy.RestoreSaveStateAsync(state).WaitAsync(TimeSpan.FromSeconds(5)));
        _stop.Cancel();
        await otherRun.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private Gameboy CreateGameboyInstance()
    {
        var cartridge = new Cartridge(new GameboyOptions(_romPath));
        return new Gameboy(new GameboyOptions(_romPath), cartridge,
            new NullDisplay(), new NullController(), new NullSoundOutput(), new NullSerialEndpoint());
    }

    public void Dispose()
    {
        if (!_stop.IsCancellationRequested)
        {
            _stop.Cancel();
            try { _run.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { }
        }

        _stop.Dispose();
        if (Directory.Exists(_rootDirectory))
        {
            Directory.Delete(_rootDirectory, true);
        }
    }
}
