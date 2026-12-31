using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using CoreBoy.state;
using CoreBoy.controller;
using CoreBoy.cpu;
using CoreBoy.gpu;
using CoreBoy.gui;
using CoreBoy.memory;
using CoreBoy.memory.cart;
using CoreBoy.serial;
using CoreBoy.sound;
using Timer = CoreBoy.timer.Timer;

namespace CoreBoy
{
    public class Gameboy : IRunnable
    {
        public static readonly int TicksPerSec = 4_194_304;

        public Mmu Mmu { get; }
        public Cpu Cpu { get; }
        public SpeedMode SpeedMode { get; }

        public bool Pause { get; set; }

        private readonly Cartridge _cartridge;
        private readonly InterruptManager _interruptManager;
        private readonly Joypad _joypad;
        private readonly Ram _wram0;
        private readonly Ram _wram1;
        private readonly GbcRam _gbcRam;
        private readonly UndocumentedGbcRegisters _undocumentedGbcRegisters;
        private readonly Ram _hram;
        private readonly Gpu _gpu;
        private readonly Timer _timer;
        private readonly Dma _dma;
        private readonly Hdma _hdma;
        private readonly IDisplay _display;
        private readonly Sound _sound;
        private readonly ISoundOutput _soundOutput;
        private readonly SerialPort _serialPort;

        private readonly ConcurrentQueue<SaveStateCommand> _saveStateCommands = new();
        private readonly object _saveStateCommandLock = new();
        private readonly bool _gbc;
        private readonly byte[] _romSha256;
        private readonly int _romSize;
        private readonly int _cartridgeRamSize;
        private volatile bool _asyncPaused;
        private bool _resetFrameSchedule;
        private bool _running;
        private bool _lcdDisabled;
        private bool _requestedScreenRefresh;
        private long _emulatedTicks;

        private sealed class SaveStateCommand
        {
            public SaveStateCommand(SaveStateCommandType type, byte[]? data = null)
            {
                Type = type;
                Data = data;
            }

            public SaveStateCommandType Type { get; }
            public byte[]? Data { get; }
            public TaskCompletionSource<byte[]?> Completion { get; } =
                new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private enum SaveStateCommandType
        {
            Pause,
            Capture,
            Restore,
            Resume
        }

        public Gameboy(
            GameboyOptions options, 
            Cartridge rom, 
            IDisplay display, 
            IController controller,
            ISoundOutput soundOutput,
            SerialEndpoint serialEndpoint)
        {
            _display = display;
            _cartridge = rom;
            _gbc = rom.Gbc;
            _soundOutput = soundOutput;
            _romSha256 = (byte[])rom.RomSha256.Clone();
            _romSize = rom.RomSize;
            _cartridgeRamSize = GetCartridgeRamSize(rom);
            SpeedMode = new SpeedMode();

            _interruptManager = new InterruptManager(_gbc);

            _timer = new Timer(_interruptManager, SpeedMode);
            Mmu = new Mmu();

            var oamRam = new Ram(0xfe00, 0x00a0);

            _dma = new Dma(Mmu, oamRam, SpeedMode);
            _gpu = new Gpu(display, _interruptManager, _dma, oamRam, _gbc);
            _hdma = new Hdma(Mmu);
            _hdma.OnLcdSwitch(_gpu.IsLcdEnabled());
            _sound = new Sound(soundOutput, _gbc);
            _serialPort = new SerialPort(_interruptManager, serialEndpoint, SpeedMode);
            _joypad = new Joypad(_interruptManager, controller);
            _wram0 = new Ram(0xc000, 0x1000);
            _wram1 = new Ram(0xd000, 0x1000);
            _gbcRam = _gbc ? new GbcRam() : null!;
            _undocumentedGbcRegisters = _gbc ? new UndocumentedGbcRegisters() : null!;
            _hram = new Ram(0xff80, 0x7f);

            Mmu.AddAddressSpace(rom);
            Mmu.AddAddressSpace(_gpu);
            Mmu.AddAddressSpace(_joypad);
            Mmu.AddAddressSpace(_interruptManager);
            Mmu.AddAddressSpace(_serialPort);
            Mmu.AddAddressSpace(_timer);
            Mmu.AddAddressSpace(_dma);
            Mmu.AddAddressSpace(_sound);

            Mmu.AddAddressSpace(_wram0);
            if (_gbc)
            {
                Mmu.AddAddressSpace(SpeedMode);
                Mmu.AddAddressSpace(_hdma);
                Mmu.AddAddressSpace(_gbcRam);
                Mmu.AddAddressSpace(_undocumentedGbcRegisters);
            }
            else
            {
                Mmu.AddAddressSpace(_wram1);
            }

            Mmu.AddAddressSpace(_hram);
            Mmu.AddAddressSpace(new ShadowAddressSpace(Mmu, 0xe000, 0xc000, 0x1e00));

            Cpu = new Cpu(Mmu, _interruptManager, _gpu, display, SpeedMode);

            _interruptManager.DisableInterrupts(false);
            
            if (!options.UseBootstrap)
            {
                InitiliseRegisters();
            }
        }

        private void InitiliseRegisters()
        {
            var registers = Cpu.Registers;

            if (_gbc)
            {
                // Post-boot state of the CGB boot ROM.
                registers.SetAf(0x1180);
                registers.SetBc(0x0000);
                registers.SetDe(0xff56);
                registers.SetHl(0x000d);
            }
            else
            {
                // Post-boot state of the DMG boot ROM.
                registers.SetAf(0x01b0);
                registers.SetBc(0x0013);
                registers.SetDe(0x00d8);
                registers.SetHl(0x014d);
            }

            registers.SP = 0xfffe;
            registers.PC = 0x0100;
        }

        public Task PauseAsync() => EnqueueSaveStateCommand(new SaveStateCommand(SaveStateCommandType.Pause));

        public Task ResumeAsync() => EnqueueSaveStateCommand(new SaveStateCommand(SaveStateCommandType.Resume));

        public async Task<byte[]> CaptureSaveStateAsync()
        {
            var command = new SaveStateCommand(SaveStateCommandType.Capture);
            return (await EnqueueSaveStateCommand(command).ConfigureAwait(false))!;
        }

        public Task RestoreSaveStateAsync(byte[] data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            return EnqueueSaveStateCommand(new SaveStateCommand(SaveStateCommandType.Restore, (byte[])data.Clone()));
        }

        public void Run(CancellationToken token)
        {
            var nextFrameDue = Stopwatch.GetTimestamp();
            const int frameTicks = 70224;
            var framePeriod = Stopwatch.Frequency * 70224L / TicksPerSec;
            lock (_saveStateCommandLock)
            {
                _running = true;
            }

            try
            {
                while (!token.IsCancellationRequested)
                {
                    ProcessSaveStateCommands();
                    if (_resetFrameSchedule)
                    {
                        nextFrameDue = Stopwatch.GetTimestamp();
                        _resetFrameSchedule = false;
                    }

                    if (Pause || _asyncPaused)
                    {
                        Thread.Sleep(10);
                        nextFrameDue = Stopwatch.GetTimestamp();
                        continue;
                    }

                    for (var tick = 0; tick < frameTicks && !token.IsCancellationRequested; tick++)
                    {
                        Tick();
                        _emulatedTicks++;
                    }

                    ProcessSaveStateCommands();
                    if (_resetFrameSchedule)
                    {
                        nextFrameDue = Stopwatch.GetTimestamp();
                        _resetFrameSchedule = false;
                    }
                    else
                    {
                        nextFrameDue += framePeriod;
                    }
                    var remaining = nextFrameDue - Stopwatch.GetTimestamp();
                    if (remaining > 0)
                    {
                        var sleepMilliseconds = (int)(remaining * 1000L / Stopwatch.Frequency);
                        if (sleepMilliseconds > 0)
                        {
                            Thread.Sleep(sleepMilliseconds);
                        }
                    }
                    else if (remaining < -framePeriod * 4)
                    {
                        nextFrameDue = Stopwatch.GetTimestamp();
                    }
                }
            }
            finally
            {
                FailPendingSaveStateCommands(new OperationCanceledException("The emulator has stopped."));
            }
        }

        private Task<byte[]?> EnqueueSaveStateCommand(SaveStateCommand command)
        {
            lock (_saveStateCommandLock)
            {
                if (!_running)
                {
                    var exception = new InvalidOperationException("The emulator is not running.");
                    command.Completion.SetException(exception);
                }
                else
                {
                    _saveStateCommands.Enqueue(command);
                }
            }

            return command.Completion.Task;
        }

        private void ProcessSaveStateCommands()
        {
            while (_saveStateCommands.TryDequeue(out var command))
            {
                try
                {
                    switch (command.Type)
                    {
                        case SaveStateCommandType.Pause:
                            _asyncPaused = true;
                            command.Completion.SetResult(null);
                            break;
                        case SaveStateCommandType.Resume:
                            _asyncPaused = false;
                            _resetFrameSchedule = true;
                            command.Completion.SetResult(null);
                            break;
                        case SaveStateCommandType.Capture:
                            command.Completion.SetResult(CaptureSaveState());
                            break;
                        case SaveStateCommandType.Restore:
                            RestoreSaveState(command.Data!);
                            _resetFrameSchedule = true;
                            command.Completion.SetResult(null);
                            break;
                    }
                }
                catch (Exception exception)
                {
                    command.Completion.TrySetException(exception);
                }
            }
        }

        private void FailPendingSaveStateCommands(Exception exception)
        {
            lock (_saveStateCommandLock)
            {
                _running = false;
                while (_saveStateCommands.TryDequeue(out var command))
                {
                    command.Completion.TrySetException(exception);
                }
            }
        }

        private byte[] CaptureSaveState()
        {
            var header = new SaveStateHeader
            {
                RomSha256 = (byte[])_romSha256.Clone(),
                RomSize = _romSize,
                Title = _cartridge.Title,
                CartridgeType = _cartridge.CartridgeTypeId,
                MapperId = _cartridge.MapperId,
                CgbFlag = _cartridge.RomCgbFlag,
                CreatedUtcTicks = DateTime.UtcNow.Ticks,
                EmulatedTicks = _emulatedTicks,
                Reserved = 0
            };

            return SaveStateFormat.Write(header, writer =>
            {
                writer.WriteSection(SaveStateFormat.SectionMeta, section =>
                {
                    section.WriteInt32(2);
                    section.WriteInt32(_cartridgeRamSize);
                    section.WriteInt32(_cartridge.RomBanks);
                    section.WriteInt32(_cartridge.RamBanks);
                    section.WriteInt32(_gbc ? 1 : 0);
                });
                writer.WriteSection(SaveStateFormat.SectionCpu, Cpu.SaveState);
                writer.WriteSection(SaveStateFormat.SectionInterrupts, _interruptManager.SaveState);
                writer.WriteSection(SaveStateFormat.SectionSpeedMode, SpeedMode.SaveState);
                writer.WriteSection(SaveStateFormat.SectionTimer, _timer.SaveState);
                writer.WriteSection(SaveStateFormat.SectionDma, _dma.SaveState);
                writer.WriteSection(SaveStateFormat.SectionHdma, _hdma.SaveState);
                writer.WriteSection(SaveStateFormat.SectionMmu, SaveMmuState);
                writer.WriteSection(SaveStateFormat.SectionGpu, _gpu.SaveState);
                writer.WriteSection(SaveStateFormat.SectionApu, _sound.SaveState);
                writer.WriteSection(SaveStateFormat.SectionSerial, _serialPort.SaveState);
                writer.WriteSection(SaveStateFormat.SectionCartridge, _cartridge.SaveState);
                writer.WriteSection(SaveStateFormat.SectionSram, _cartridge.SaveSram);
                if (_cartridge.MapperId == 3)
                {
                    writer.WriteSection(SaveStateFormat.SectionRtc, _cartridge.SaveRtcState);
                }
            });
        }

        private void SaveMmuState(StateWriter writer)
        {
            _wram0.SaveState(writer);
            if (_gbc)
            {
                _gbcRam.SaveState(writer);
                _undocumentedGbcRegisters.SaveState(writer);
            }
            else
            {
                _wram1.SaveState(writer);
            }

            _hram.SaveState(writer);
            _joypad.SaveState(writer);
        }

        private void RestoreSaveState(byte[] data)
        {
            var file = SaveStateFile.Parse(data);
            var header = file.Header;
            if (!CryptographicOperations.FixedTimeEquals(header.RomSha256, _romSha256) ||
                header.RomSize != _romSize ||
                header.CartridgeType != _cartridge.CartridgeTypeId ||
                header.MapperId != _cartridge.MapperId ||
                !string.Equals(header.Title, _cartridge.Title, StringComparison.Ordinal) ||
                header.EmulatedTicks < 0 || header.Flags != 0 || header.Reserved != 0)
            {
                throw new InvalidDataException(SaveStateFormat.DifferentRomMessage);
            }

            if (header.CgbFlag != _cartridge.RomCgbFlag)
            {
                throw new InvalidDataException(SaveStateFormat.DifferentRomMessage);
            }

            ValidateSections(file);
            var backup = CaptureSaveState();
            try
            {
                ApplySaveState(file, header.EmulatedTicks);
            }
            catch
            {
                try
                {
                    var backupFile = SaveStateFile.Parse(backup);
                    ApplySaveState(backupFile, backupFile.Header.EmulatedTicks);
                }
                catch
                {
                    // Preserve the original validation error if rollback also fails.
                }

                throw;
            }
        }

        private void ApplySaveState(SaveStateFile file, long emulatedTicks)
        {
            LoadComponent(file, SaveStateFormat.SectionSpeedMode, SpeedMode.LoadState);
            var metadata = file.OpenSection(SaveStateFormat.SectionMeta);
            var stateVersion = metadata.ReadInt32();
            LoadComponent(file, SaveStateFormat.SectionCpu,
                reader => Cpu.LoadState(reader, stateVersion == 1));
            LoadComponent(file, SaveStateFormat.SectionInterrupts, _interruptManager.LoadState);
            LoadComponent(file, SaveStateFormat.SectionTimer, _timer.LoadState);
            LoadComponent(file, SaveStateFormat.SectionDma, _dma.LoadState);
            LoadComponent(file, SaveStateFormat.SectionHdma, _hdma.LoadState);
            LoadComponent(file, SaveStateFormat.SectionMmu, LoadMmuState);
            LoadComponent(file, SaveStateFormat.SectionGpu, _gpu.LoadState);
            LoadComponent(file, SaveStateFormat.SectionApu, _sound.LoadState);
            LoadComponent(file, SaveStateFormat.SectionSerial, _serialPort.LoadState);
            LoadComponent(file, SaveStateFormat.SectionCartridge, _cartridge.LoadState);
            LoadComponent(file, SaveStateFormat.SectionSram, _cartridge.LoadSram);
            if (_cartridge.MapperId == 3)
            {
                LoadComponent(file, SaveStateFormat.SectionRtc, _cartridge.LoadRtcState);
            }

            _emulatedTicks = emulatedTicks;
            _cartridge.SaveBattery();
            SynchronizeAfterRestore();
        }

        private static void LoadComponent(SaveStateFile file, ushort id, Action<StateReader> load)
        {
            var reader = file.OpenSection(id);
            load(reader);
            reader.EnsureEnd();
        }

        private void LoadMmuState(StateReader reader)
        {
            _wram0.LoadState(reader);
            if (_gbc)
            {
                _gbcRam.LoadState(reader);
                _undocumentedGbcRegisters.LoadState(reader);
            }
            else
            {
                _wram1.LoadState(reader);
            }

            _hram.LoadState(reader);
            _joypad.LoadState(reader);
            reader.EnsureEnd();
        }

        private void ValidateSections(SaveStateFile file)
        {
            var required = new[]
            {
                SaveStateFormat.SectionMeta,
                SaveStateFormat.SectionCpu,
                SaveStateFormat.SectionInterrupts,
                SaveStateFormat.SectionSpeedMode,
                SaveStateFormat.SectionTimer,
                SaveStateFormat.SectionDma,
                SaveStateFormat.SectionHdma,
                SaveStateFormat.SectionMmu,
                SaveStateFormat.SectionGpu,
                SaveStateFormat.SectionApu,
                SaveStateFormat.SectionSerial,
                SaveStateFormat.SectionCartridge,
                SaveStateFormat.SectionSram
            };
            if (required.Any(id => !file.HasSection(id)) ||
                file.HasSection(SaveStateFormat.SectionRtc) != (_cartridge.MapperId == 3))
            {
                throw new InvalidDataException(SaveStateFormat.DamagedMessage);
            }

            var reader = file.OpenSection(SaveStateFormat.SectionMeta);
            var stateVersion = reader.ReadInt32();
            if ((stateVersion != 1 && stateVersion != 2) ||
                reader.ReadInt32() != _cartridgeRamSize ||
                reader.ReadInt32() != _cartridge.RomBanks ||
                reader.ReadInt32() != _cartridge.RamBanks ||
                reader.ReadInt32() != (_gbc ? 1 : 0))
            {
                throw new InvalidDataException(SaveStateFormat.DifferentRomMessage);
            }

            reader.EnsureEnd();
        }

        private void SynchronizeAfterRestore()
        {
            var lcdEnabled = _gpu.IsLcdEnabled();
            if (_lcdDisabled != !lcdEnabled)
            {
                _lcdDisabled = !lcdEnabled;
                _hdma.OnLcdSwitch(lcdEnabled);
                if (lcdEnabled)
                {
                    _display.WaitForRefresh();
                }
                else
                {
                    _display.RequestRefresh();
                }
            }

            _display.Enabled = lcdEnabled;
            if (lcdEnabled)
            {
                _display.WaitForRefresh();
            }
            else
            {
                _display.RequestRefresh();
            }

            _requestedScreenRefresh = false;
            (_soundOutput as ISaveStateSoundOutput)?.Reset();
        }


        private static int GetCartridgeRamSize(Cartridge cartridge)
        {
            if (cartridge.MapperId == 2)
            {
                return 0x200;
            }

            var banks = Math.Max(cartridge.RamBanks, cartridge.Type.IsRam() ? 1 : 0);
            return banks * 0x2000;
        }

        public Gpu.Mode? Tick()
        {
            _timer.Tick();
            if (_hdma.IsTransferInProgress())
            {
                _hdma.Tick();
            }
            else
            {
                Cpu.Tick();
            }

            _dma.Tick();
            _sound.Tick();
            _serialPort.Tick();
            var newMode = _gpu.Tick();
            if (newMode.HasValue)
            {
                _hdma.OnGpuUpdate(newMode.Value);
            }

            if (!_lcdDisabled && !_gpu.IsLcdEnabled())
            {
                _lcdDisabled = true;
                _hdma.OnLcdSwitch(false);
                _display.RequestRefresh();
            }
            else if (_lcdDisabled && _gpu.IsLcdEnabled())
            {
                _lcdDisabled = false;
                // Wait until the pending frame swap is done before the GPU
                // starts writing pixels again.
                _display.WaitForRefresh();
                _hdma.OnLcdSwitch(true);
            }

            if (newMode == Gpu.Mode.VBlank)
            {
                _requestedScreenRefresh = true;
                _display.RequestRefresh();
            }
            else if (_requestedScreenRefresh && newMode == Gpu.Mode.OamSearch)
            {
                // VBlank is over and the next frame begins. Block until the
                // display thread has swapped the buffers, otherwise the frame
                // would be written into a buffer that is reset mid-frame.
                _requestedScreenRefresh = false;
                _display.WaitForRefresh();
            }

            return newMode;
        }
    }
}
