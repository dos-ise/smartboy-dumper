using System.Diagnostics;
using System.Threading;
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

        private readonly Gpu _gpu;
        private readonly Timer _timer;
        private readonly Dma _dma;
        private readonly Hdma _hdma;
        private readonly IDisplay _display;
        private readonly Sound _sound;
        private readonly SerialPort _serialPort;

        private readonly bool _gbc;
        private bool _lcdDisabled;
        private bool _requestedScreenRefresh;

        public Gameboy(
            GameboyOptions options, 
            Cartridge rom, 
            IDisplay display, 
            IController controller,
            ISoundOutput soundOutput,
            SerialEndpoint serialEndpoint)
        {
            _display = display;
            _gbc = rom.Gbc;
            SpeedMode = new SpeedMode();

            var interruptManager = new InterruptManager(_gbc);

            _timer = new Timer(interruptManager, SpeedMode);
            Mmu = new Mmu();

            var oamRam = new Ram(0xfe00, 0x00a0);

            _dma = new Dma(Mmu, oamRam, SpeedMode);
            _gpu = new Gpu(display, interruptManager, _dma, oamRam, _gbc);
            _hdma = new Hdma(Mmu);
            _hdma.OnLcdSwitch(_gpu.IsLcdEnabled());
            _sound = new Sound(soundOutput, _gbc);
            _serialPort = new SerialPort(interruptManager, serialEndpoint, SpeedMode);

            Mmu.AddAddressSpace(rom);
            Mmu.AddAddressSpace(_gpu);
            Mmu.AddAddressSpace(new Joypad(interruptManager, controller));
            Mmu.AddAddressSpace(interruptManager);
            Mmu.AddAddressSpace(_serialPort);
            Mmu.AddAddressSpace(_timer);
            Mmu.AddAddressSpace(_dma);
            Mmu.AddAddressSpace(_sound);

            Mmu.AddAddressSpace(new Ram(0xc000, 0x1000));
            if (_gbc)
            {
                Mmu.AddAddressSpace(SpeedMode);
                Mmu.AddAddressSpace(_hdma);
                Mmu.AddAddressSpace(new GbcRam());
                Mmu.AddAddressSpace(new UndocumentedGbcRegisters());
            }
            else
            {
                Mmu.AddAddressSpace(new Ram(0xd000, 0x1000));
            }

            Mmu.AddAddressSpace(new Ram(0xff80, 0x7f));
            Mmu.AddAddressSpace(new ShadowAddressSpace(Mmu, 0xe000, 0xc000, 0x1e00));

            Cpu = new Cpu(Mmu, interruptManager, _gpu, display, SpeedMode);

            interruptManager.DisableInterrupts(false);
            
            if (!options.UseBootstrap)
            {
                InitiliseRegisters();
            }
        }

        private void InitiliseRegisters()
        {
            var registers = Cpu.Registers;

            registers.SetAf(0x01b0);
            if (_gbc)
            {
                registers.A = 0x11;
            }

            registers.SetBc(0x0013);
            registers.SetDe(0x00d8);
            registers.SetHl(0x014d);
            registers.SP = 0xfffe;
            registers.PC = 0x0100;
        }

        public void Run(CancellationToken token)
        {
            var nextFrameDue = Stopwatch.GetTimestamp();
            const int frameTicks = 70224;
            var framePeriod = Stopwatch.Frequency * 70224L / TicksPerSec;

            while (!token.IsCancellationRequested)
            {
                if (Pause)
                {
                    Thread.Sleep(10);
                    nextFrameDue = Stopwatch.GetTimestamp();
                    continue;
                }

                for (var tick = 0; tick < frameTicks && !token.IsCancellationRequested; tick++)
                {
                    Tick();
                }

                nextFrameDue += framePeriod;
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
