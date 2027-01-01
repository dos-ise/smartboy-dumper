using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using CoreBoy.cpu.op;
using CoreBoy.cpu.opcode;
using CoreBoy.gpu;

namespace CoreBoy.cpu
{
    [SuppressMessage("ReSharper", "InconsistentNaming")]
    public enum State
    {
        OPCODE,
        EXT_OPCODE,
        OPERAND,
        RUNNING,
        IRQ_READ_IF,
        IRQ_READ_IE,
        IRQ_PUSH_1,
        IRQ_PUSH_2,
        IRQ_JUMP,
        STOPPED,
        HALTED
    }

    public class Cpu
    {
        public Registers Registers { get; set; }
        public Opcode CurrentOpcode { get; private set; }
        public State State { get; private set; } = State.OPCODE;

        private readonly IAddressSpace _addressSpace;
        private readonly InterruptManager _interruptManager;
        private readonly Gpu _gpu;
        private readonly IDisplay _display;
        private readonly SpeedMode _speedMode;

        private int _opcode1;
        private int _opcode2;
        private readonly int[] _operand = new int[2];
        private List<Op> _ops;
        private int _operandIndex;
        private int _opIndex;


        private int _opContext;
        private int _interruptFlag;
        private int _interruptEnabled;

        private InterruptManager.InterruptType _requestedIrq;

        private int _clockCycle;
        private bool _haltBugMode;
        private readonly Opcodes _opcodes;
        private int _speed = 1;
        private int _cyclesPerInstruction = 4;

        public Cpu(IAddressSpace addressSpace, InterruptManager interruptManager, Gpu gpu, IDisplay display, SpeedMode speedMode)
        {
            Registers = new Registers();
            _opcodes = new Opcodes();
            _addressSpace = addressSpace;
            _interruptManager = interruptManager;
            _gpu = gpu;
            _display = display;
            _speedMode = speedMode;
            _speed = speedMode.GetSpeedMode();
            _cyclesPerInstruction = 4 / _speed;
            speedMode.SpeedChanged += OnSpeedChanged;
        }

        private void OnSpeedChanged()
        {
            _speed = _speedMode.GetSpeedMode();
            _cyclesPerInstruction = 4 / _speed;
        }

        internal void SaveState(state.StateWriter writer)
        {
            Registers.SaveState(writer);
            writer.WriteInt32((int)State);
            writer.WriteInt32(_opcode1);
            writer.WriteInt32(_opcode2);
            writer.WriteIntArray(_operand);
            writer.WriteInt32(_operandIndex);
            writer.WriteInt32(_opIndex);
            writer.WriteInt32(_opContext);
            writer.WriteInt32(_interruptFlag);
            writer.WriteInt32(_interruptEnabled);
            writer.WriteInt32(_requestedIrq?.Ordinal ?? -1);
            writer.WriteInt32(_clockCycle);
            writer.WriteBool(_haltBugMode);
        }

        internal void LoadState(state.StateReader reader, bool legacyByteOpContext = false)
        {
            Registers.LoadState(reader);
            State = (State)reader.ReadRange((int)State.HALTED);
            _opcode1 = reader.ReadInt32();
            _opcode2 = reader.ReadInt32();
            reader.ReadIntArrayInto(_operand, 0, _operand.Length);
            _operandIndex = reader.ReadInt32();
            _opIndex = reader.ReadInt32();
            _opContext = legacyByteOpContext ? reader.ReadByte() : reader.ReadInt32();
            _interruptFlag = reader.ReadInt32();
            _interruptEnabled = reader.ReadInt32();
            var irqOrdinal = reader.ReadInt32();
            if (irqOrdinal < -1 || irqOrdinal >= InterruptManager.InterruptType.All.Length)
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            _requestedIrq = irqOrdinal < 0 ? null : InterruptManager.InterruptType.All[irqOrdinal];
            _clockCycle = reader.ReadRange(Math.Max(0, _cyclesPerInstruction - 1));
            _haltBugMode = reader.ReadBool();

            CurrentOpcode = null;
            _ops = null;
            if (_opcode1 < 0 || _opcode1 > 0xff || _opcode2 < 0 || _opcode2 > 0xff ||
                _operandIndex < 0 || _operandIndex > 2 || _opContext < 0 || _opContext > 0xffff ||
                _clockCycle < 0 ||
                _interruptFlag < 0 || _interruptFlag > 0xff ||
                _interruptEnabled < 0 || _interruptEnabled > 0xff)
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            if (State == State.OPCODE || State == State.HALTED || State == State.STOPPED)
            {
                if (_operandIndex != 0 || _requestedIrq != null)
                {
                    throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
                }

                _opIndex = 0;
                _opContext = 0;
            }
            else if (State == State.EXT_OPCODE)
            {
                if (_opcode1 != 0xcb && _opcode1 != 0x10 || _operandIndex != 0 || _opIndex != 0)
                {
                    throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
                }

                if (_opcode1 == 0xcb)
                {
                    CurrentOpcode = _opcodes.ExtCommands[_opcode2];
                }
                else
                {
                    CurrentOpcode = _opcodes.Commands[_opcode1];
                }
            }
            else if (State == State.OPERAND || State == State.RUNNING)
            {
                CurrentOpcode = _opcode1 == 0xcb
                    ? _opcodes.ExtCommands[_opcode2]
                    : _opcodes.Commands[_opcode1];
                if (CurrentOpcode == null)
                {
                    throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
                }

                _ops = CurrentOpcode.Ops;
                if (_operandIndex > CurrentOpcode.Length ||
                    _opIndex < 0 || _opIndex > _ops.Count ||
                    State == State.OPERAND && _opIndex != 0)
                {
                    throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
                }
            }
            else if (_requestedIrq == null && State is State.IRQ_JUMP or State.IRQ_PUSH_1 or State.IRQ_PUSH_2)
            {
                throw new InvalidDataException(state.SaveStateFormat.DamagedMessage);
            }

            reader.EnsureEnd();
        }

        public void Tick()
        {
            _clockCycle++;
            if (_clockCycle >= _cyclesPerInstruction)
            {
                _clockCycle = 0;
            }
            else
            {
                return;
            }

            if (State == State.OPCODE || State == State.HALTED || State == State.STOPPED)
            {
                if (_interruptManager.IsIme() && _interruptManager.IsInterruptRequested())
                {
                    if (State == State.STOPPED)
                    {
                        _display.Enabled = true;
                    }

                    State = State.IRQ_READ_IF;
                }
            }

            switch (State)
            {
                case State.IRQ_READ_IF:
                case State.IRQ_READ_IE:
                case State.IRQ_PUSH_1:
                case State.IRQ_PUSH_2:
                case State.IRQ_JUMP:
                    HandleInterrupt();
                    return;
                case State.HALTED when _interruptManager.IsInterruptRequested():
                    State = State.OPCODE;
                    break;
            }

            if (State == State.HALTED || State == State.STOPPED)
            {
                return;
            }

            var accessedMemory = false;

            while (true)
            {
                var pc = Registers.PC;
                switch (State)
                {
                    case State.OPCODE:
                        ClearState();
                        _opcode1 = _addressSpace.GetByte(pc);
                        accessedMemory = true;
                        if (_opcode1 == 0xcb)
                        {
                            State = State.EXT_OPCODE;
                        }
                        else if (_opcode1 == 0x10)
                        {
                            CurrentOpcode = _opcodes.Commands[_opcode1];
                            State = State.EXT_OPCODE;
                        }
                        else
                        {
                            State = State.OPERAND;
                            CurrentOpcode = _opcodes.Commands[_opcode1];
                            if (CurrentOpcode == null)
                            {
                                throw new InvalidOperationException($"No command for 0x{_opcode1:X2}");
                            }
                        }

                        if (!_haltBugMode)
                        {
                            Registers.IncrementPc();
                        }
                        else
                        {
                            _haltBugMode = false;
                        }

                        break;

                    case State.EXT_OPCODE:
                        if (accessedMemory)
                        {
                            return;
                        }

                        accessedMemory = true;
                        _opcode2 = _addressSpace.GetByte(pc);
                        CurrentOpcode ??= _opcodes.ExtCommands[_opcode2];

                        if (CurrentOpcode == null)
                        {
                            throw new InvalidOperationException($"No command for {_opcode2:X}cb 0x{_opcode2:X2}");
                        }

                        State = State.OPERAND;
                        Registers.IncrementPc();
                        break;

                    case State.OPERAND:
                        while (_operandIndex < CurrentOpcode.Length)
                        {
                            if (accessedMemory)
                            {
                                return;
                            }

                            accessedMemory = true;
                            _operand[_operandIndex++] = _addressSpace.GetByte(pc);
                            Registers.IncrementPc();
                        }

                        _ops = CurrentOpcode.Ops;
                        State = State.RUNNING;
                        break;

                    case State.RUNNING:
                        if (_opcode1 == 0x10)
                        {
                            if (_speedMode.OnStop())
                            {
                                State = State.OPCODE;
                            }
                            else
                            {
                                State = State.STOPPED;
                                _display.Enabled = false;
                            }

                            return;
                        }
                        else if (_opcode1 == 0x76)
                        {
                            // EI before HALT must take effect before the CPU enters HALT.
                            _interruptManager.OnInstructionFinished();
                            if (_interruptManager.IsHaltBug())
                            {
                                State = State.OPCODE;
                                _haltBugMode = true;
                                return;
                            }
                            else
                            {
                                State = State.HALTED;
                                return;
                            }
                        }

                        if (_opIndex < _ops.Count)
                        {
                            var op = _ops[_opIndex];
                            var opAccessesMemory = op.ReadsMemoryFlag || op.WritesMemoryFlag;
                            if (accessedMemory && opAccessesMemory)
                            {
                                return;
                            }

                            _opIndex++;

                            if (op.MayCauseOemBug)
                            {
                                var corruptionType = op.CausesOemBug(Registers, _opContext);
                                if (corruptionType != null)
                                {
                                    HandleSpriteBug(corruptionType.Value);
                                }
                            }

                            _opContext = op.Execute(Registers, _addressSpace, _operand, _opContext);
                            if (op.HasSwitchInterrupts)
                            {
                                op.SwitchInterrupts(_interruptManager);
                            }

                            if (!op.AlwaysProceeds && !op.Proceed(Registers))
                            {
                                _opIndex = _ops.Count;
                                break;
                            }

                            if (op.ForceFinishFlag)
                            {
                                return;
                            }

                            if (opAccessesMemory)
                            {
                                accessedMemory = true;
                            }
                        }

                        if (_opIndex >= _ops.Count)
                        {
                            State = State.OPCODE;
                            _operandIndex = 0;
                            _interruptManager.OnInstructionFinished();
                            return;
                        }

                        break;

                    case State.HALTED:
                    case State.STOPPED:
                        return;
                }
            }
        }

        private void HandleInterrupt()
        {
            switch (State)
            {
                case State.IRQ_READ_IF:
                    _interruptFlag = _addressSpace.GetByte(0xff0f);
                    State = State.IRQ_READ_IE;
                    break;

                case State.IRQ_READ_IE:
                    _interruptEnabled = _addressSpace.GetByte(0xffff);
                    _requestedIrq = null;
                    foreach (var irq in InterruptManager.InterruptType.All)
                    {
                        if ((_interruptFlag & _interruptEnabled & (1 << irq.Ordinal)) != 0)
                        {
                            _requestedIrq = irq;
                            break;
                        }
                    }

                    if (_requestedIrq == null)
                    {
                        State = State.OPCODE;
                    }
                    else
                    {
                        State = State.IRQ_PUSH_1;
                        _interruptManager.DisableInterrupts(false);
                    }

                    break;

                case State.IRQ_PUSH_1:
                    Registers.DecrementSp();
                    _addressSpace.SetByte(Registers.SP, (Registers.PC & 0xff00) >> 8);
                    State = State.IRQ_PUSH_2;
                    break;

                case State.IRQ_PUSH_2:
                {
                    // The high byte push may have written to IE (or IF), so the
                    // pending interrupt set must be re-evaluated before committing
                    // the dispatch. The low byte push is already too late to cancel.
                    _interruptFlag = _addressSpace.GetByte(0xff0f);
                    _interruptEnabled = _addressSpace.GetByte(0xffff);
                    InterruptManager.InterruptType nextIrq = null;
                    foreach (var irq in InterruptManager.InterruptType.All)
                    {
                        if ((_interruptFlag & _interruptEnabled & (1 << irq.Ordinal)) != 0)
                        {
                            nextIrq = irq;
                            break;
                        }
                    }

                    if (nextIrq == null)
                    {
                        Registers.PC = 0x0000;
                        _requestedIrq = null;
                        State = State.OPCODE;
                        break;
                    }

                    _requestedIrq = nextIrq;
                    _interruptManager.ClearInterrupt(_requestedIrq);
                    Registers.DecrementSp();
                    _addressSpace.SetByte(Registers.SP, Registers.PC & 0x00ff);
                    State = State.IRQ_JUMP;
                    break;
                }

                case State.IRQ_JUMP:
                    Registers.PC = _requestedIrq.Handler;
                    _requestedIrq = null;
                    State = State.OPCODE;
                    break;
            }
        }

        private void HandleSpriteBug(SpriteBug.CorruptionType type)
        {
            if (!_gpu.GetLcdc().IsLcdEnabled())
            {
                return;
            }

            var stat = _addressSpace.GetByte(GpuRegister.Stat.Address);
            if ((stat & 0b11) == (int) Gpu.Mode.OamSearch && _gpu.GetTicksInLine() < 79)
            {
                SpriteBug.CorruptOam(_addressSpace, type, _gpu.GetTicksInLine());
            }
        }

        public void ClearState()
        {
            _opcode1 = 0;
            _opcode2 = 0;
            CurrentOpcode = null;
            _ops = null;

            _operand[0] = 0x00;
            _operand[1] = 0x00;
            _operandIndex = 0;

            _opIndex = 0;
            _opContext = 0;

            _interruptFlag = 0;
            _interruptEnabled = 0;
            _requestedIrq = null;
        }
    }
}


