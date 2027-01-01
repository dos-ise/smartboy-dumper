using System.Linq;
using CoreBoy.cpu;
using CoreBoy.gpu.phase;
using CoreBoy.memory;

namespace CoreBoy.gpu
{
    public class Gpu : IAddressSpace
    {
        public enum Mode
        {
            HBlank,
            VBlank,
            OamSearch,
            PixelTransfer
        }

        private readonly IAddressSpace _videoRam0;
        private readonly IAddressSpace _videoRam1;
        private readonly IAddressSpace _oamRam;
        private readonly IDisplay _display;
        private readonly InterruptManager _interruptManager;
        private readonly Dma _dma;
        private readonly Lcdc _lcdc;
        private readonly bool _gbc;
        private readonly ColorPalette _bgPalette;
        private readonly ColorPalette _oamPalette;
        private readonly HBlankPhase _hBlankPhase;
        private readonly OamSearch _oamSearchPhase;
        private readonly PixelTransfer _pixelTransferPhase;
        private readonly VBlankPhase _vBlankPhase;
        private readonly MemoryRegisters _r;

        private bool _lcdEnabled = true;
        private int _lcdEnabledDelay;
        private int _ticksInLine;
        private Mode _mode;

        public Gpu(IDisplay display, InterruptManager interruptManager, Dma dma, Ram oamRam, bool gbc)
        {
            _r = new MemoryRegisters(GpuRegister.Values().ToArray());
            _lcdc = new Lcdc();
            _interruptManager = interruptManager;
            _gbc = gbc;
            _videoRam0 = new Ram(0x8000, 0x2000);
            _videoRam1 = gbc ? new Ram(0x8000, 0x2000) : null;
            _oamRam = oamRam;
            _dma = dma;

            _bgPalette = new ColorPalette(0xff68);
            _oamPalette = new ColorPalette(0xff6a);
            _oamPalette.FillWithFf();

            _oamSearchPhase = new OamSearch(oamRam, _lcdc, _r);
            _pixelTransferPhase = new PixelTransfer(_videoRam0, _videoRam1, oamRam, display, _lcdc, _r, gbc, _bgPalette,
                _oamPalette);
            _hBlankPhase = new HBlankPhase();
            _vBlankPhase = new VBlankPhase();

            _mode = Mode.OamSearch;
            _oamSearchPhase.Start();

            _display = display;
        }

        private IAddressSpace GetAddressSpace(int address)
        {
            if (address >= 0x8000 && address < 0xa000)
            {
                return GetVideoRam();
            }

            if (address >= 0xfe00 && address < 0xfea0 && !_dma.IsOamBlocked())
            {
                return _oamRam;
            }

            if (address == 0xff40)
            {
                return _lcdc;
            }

            if ((address >= 0xff41 && address <= 0xff45) ||
                (address >= 0xff47 && address <= 0xff4b) ||
                address == 0xff4f)
            {
                return _r;
            }

            if (_gbc)
            {
                if (address >= 0xff68 && address <= 0xff69)
                {
                    return _bgPalette;
                }

                if (address >= 0xff6a && address <= 0xff6b)
                {
                    return _oamPalette;
                }
            }

            return null;
        }

        private IAddressSpace GetVideoRam()
        {
            if (_gbc && (_r.GetFast(GpuRegister.Vbk) & 1) == 1)
            {
                return _videoRam1;
            }

            return _videoRam0;
        }

        public bool Accepts(int address) => GetAddressSpace(address) != null;

        public void SetByte(int address, int value)
        {
            if (address == GpuRegister.Stat.Address)
            {
                SetStat(value);
                return;
            }

            if (address >= 0x8000 && address < 0xa000)
            {
                GetVideoRam().SetByte(address, value);
                return;
            }

            if (address >= 0xfe00 && address < 0xfea0)
            {
                if (!_dma.IsOamBlocked())
                {
                    _oamRam.SetByte(address, value);
                }

                return;
            }

            if (address == 0xff40)
            {
                SetLcdc(value);
                return;
            }

            if ((address >= 0xff42 && address <= 0xff45) ||
                (address >= 0xff47 && address <= 0xff4b) ||
                address == 0xff4f)
            {
                _r.SetByte(address, value);
                return;
            }

            if (_gbc)
            {
                if (address >= 0xff68 && address <= 0xff69)
                {
                    _bgPalette.SetByte(address, value);
                }
                else if (address >= 0xff6a && address <= 0xff6b)
                {
                    _oamPalette.SetByte(address, value);
                }
            }
        }

        public int GetByte(int address)
        {
            if (address == GpuRegister.Stat.Address)
            {
                return GetStat();
            }

            if (address >= 0x8000 && address < 0xa000)
            {
                return GetVideoRam().GetByte(address);
            }

            if (address >= 0xfe00 && address < 0xfea0)
            {
                return !_dma.IsOamBlocked() ? _oamRam.GetByte(address) : 0xff;
            }

            if (address == 0xff40)
            {
                return _lcdc.GetByte(address);
            }

            if (address == 0xff4f)
            {
                return _gbc ? 0xfe : 0xff;
            }

            if ((address >= 0xff42 && address <= 0xff45) ||
                (address >= 0xff47 && address <= 0xff4b))
            {
                return _r.GetByte(address);
            }

            if (_gbc)
            {
                if (address >= 0xff68 && address <= 0xff69)
                {
                    return _bgPalette.GetByte(address);
                }

                if (address >= 0xff6a && address <= 0xff6b)
                {
                    return _oamPalette.GetByte(address);
                }
            }

            return 0xff;
        }

        public Mode? Tick()
        {
            if (!_lcdEnabled)
            {
                if (_lcdEnabledDelay != -1)
                {
                    if (--_lcdEnabledDelay == 0)
                    {
                        _display.Enabled = true;
                        _lcdEnabled = true;
                    }
                }
            }

            if (!_lcdEnabled)
            {
                return null;
            }

            var oldMode = _mode;
            _ticksInLine++;
            bool phaseContinues;
            switch (_mode)
            {
                case Mode.HBlank:
                    phaseContinues = _hBlankPhase.Tick();
                    break;
                case Mode.VBlank:
                    phaseContinues = _vBlankPhase.Tick();
                    break;
                case Mode.OamSearch:
                    phaseContinues = _oamSearchPhase.Tick();
                    break;
                default:
                    phaseContinues = _pixelTransferPhase.Tick();
                    break;
            }

            if (phaseContinues)
            {
                // switch line 153 to 0
                if (_ticksInLine == 4 && _mode == Mode.VBlank && _r.GetFast(GpuRegister.Ly) == 153)
                {
                    _r.PutFast(GpuRegister.Ly, 0);
                    RequestLycEqualsLyInterrupt();
                }
            }
            else
            {
                switch (oldMode)
                {
                    case Mode.OamSearch:
                        _mode = Mode.PixelTransfer;
                        _pixelTransferPhase.Start(_oamSearchPhase.GetSprites(), _oamSearchPhase.GetSpriteCount());
                        break;

                    case Mode.PixelTransfer:
                        _mode = Mode.HBlank;
                        _hBlankPhase.Start(_ticksInLine);
                        RequestLcdcInterrupt(3);
                        break;

                    case Mode.HBlank:
                        _ticksInLine = 0;
                        if (_r.PreIncrementFast(GpuRegister.Ly) == 144)
                        {
                            _mode = Mode.VBlank;
                            _vBlankPhase.Start();
                            _interruptManager.RequestInterrupt(InterruptManager.InterruptType.VBlank);
                            RequestLcdcInterrupt(4);
                        }
                        else
                        {
                            _mode = Mode.OamSearch;
                            _oamSearchPhase.Start();
                        }

                        RequestLcdcInterrupt(5);
                        RequestLycEqualsLyInterrupt();
                        break;

                    case Mode.VBlank:
                        _ticksInLine = 0;
                        if (_r.PreIncrementFast(GpuRegister.Ly) == 1)
                        {
                            _mode = Mode.OamSearch;
                            _r.PutFast(GpuRegister.Ly, 0);
                            _oamSearchPhase.Start();
                            RequestLcdcInterrupt(5);
                        }
                        else
                        {
                            _vBlankPhase.Start();
                        }

                        RequestLycEqualsLyInterrupt();
                        break;
                }
            }

            if (oldMode == _mode)
            {
                return null;
            }

            return _mode;
        }

        public int GetTicksInLine()
        {
            return _ticksInLine;
        }

        private void RequestLcdcInterrupt(int statBit)
        {
            if ((_r.GetFast(GpuRegister.Stat) & (1 << statBit)) != 0)
            {
                _interruptManager.RequestInterrupt(InterruptManager.InterruptType.Lcdc);
            }
        }

        private void RequestLycEqualsLyInterrupt()
        {
            if (_r.GetFast(GpuRegister.Lyc) == _r.GetFast(GpuRegister.Ly))
            {
                RequestLcdcInterrupt(6);
            }
        }

        private int GetStat()
        {
            return _r.GetFast(GpuRegister.Stat) | (int) _mode |
                   (_r.GetFast(GpuRegister.Lyc) == _r.GetFast(GpuRegister.Ly) ? (1 << 2) : 0) | 0x80;
        }

        private void SetStat(int value)
        {
            _r.PutFast(GpuRegister.Stat, value & 0b11111000); // last three bits are read-only
        }

        private void SetLcdc(int value)
        {
            _lcdc.Set(value);
            if ((value & (1 << 7)) == 0)
            {
                DisableLcd();
            }
            else
            {
                EnableLcd();
            }
        }

        private void DisableLcd()
        {
            _r.PutFast(GpuRegister.Ly, 0);
            _ticksInLine = 0;
            _hBlankPhase.Start(250);
            _mode = Mode.HBlank;
            _lcdEnabled = false;
            _lcdEnabledDelay = -1;
            _display.Enabled = false;
        }

        private void EnableLcd()
        {
            _lcdEnabledDelay = 244;
        }

        public bool IsLcdEnabled()
        {
            return _lcdEnabled;
        }

        internal void SaveState(state.StateWriter writer)
        {
            ((Ram)_videoRam0).SaveState(writer);
            if (_videoRam1 != null)
            {
                ((Ram)_videoRam1).SaveState(writer);
            }

            ((Ram)_oamRam).SaveState(writer);
            _lcdc.SaveState(writer);
            _r.SaveState(writer);
            _bgPalette.SaveState(writer);
            _oamPalette.SaveState(writer);
            writer.WriteBool(_lcdEnabled);
            writer.WriteInt32(_lcdEnabledDelay);
            writer.WriteInt32(_ticksInLine);
            writer.WriteInt32((int)_mode);
            _oamSearchPhase.SaveState(writer);
            _pixelTransferPhase.SaveState(writer);
            _hBlankPhase.SaveState(writer);
            _vBlankPhase.SaveState(writer);
        }

        internal void LoadState(state.StateReader reader)
        {
            ((Ram)_videoRam0).LoadState(reader);
            if (_videoRam1 != null)
            {
                ((Ram)_videoRam1).LoadState(reader);
            }

            ((Ram)_oamRam).LoadState(reader);
            _lcdc.LoadState(reader);
            _r.LoadState(reader);
            _bgPalette.LoadState(reader);
            _oamPalette.LoadState(reader);
            _lcdEnabled = reader.ReadBool();
            _lcdEnabledDelay = reader.ReadInt32();
            _ticksInLine = reader.ReadInt32();
            _mode = (Mode)reader.ReadRange(3);
            _oamSearchPhase.LoadState(reader);
            _pixelTransferPhase.LoadState(reader, _oamSearchPhase.GetSprites());
            _hBlankPhase.LoadState(reader);
            _vBlankPhase.LoadState(reader);
            reader.EnsureEnd();

            _display.Enabled = _lcdEnabled;
        }

        public Lcdc GetLcdc()
        {
            return _lcdc;
        }
    }
}




