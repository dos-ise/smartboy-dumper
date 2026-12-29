using System.Buffers.Binary;
using CoreBoy.cpu;
using CoreBoy.gpu;
using CoreBoy.memory;
using CoreBoy.state;

namespace CoreBoy.Tests;

public sealed class CpuSaveStateTests
{
    [Theory]
    [InlineData(0x00, 1)] // NOP: fetch
    [InlineData(0xc3, 2)] // JP a16: fetch and first operand read
    [InlineData(0xea, 3)] // LD (a16),A: fetch and both operand reads
    [InlineData(0xcb, 2)] // extended opcode fetch
    [InlineData(0xcb, 3)] // extended opcode operand fetch
    [InlineData(0x10, 2)] // STOP fetch and second byte
    public void ContinuesAfterRestoreAtEveryCpuFetchBoundary(int opcode, int ticks)
    {
        var source = CreateCpu(0x200);
        var memory = (TestAddressSpace)source.AddressSpace;
        memory.Write(0x200, opcode);
        memory.Write(0x201, 0x34);
        memory.Write(0x202, 0x12);
        memory.Write(0x203, 0xcb);
        memory.Write(0x204, 0x7c);
        memory.Write(0x205, 0x00);
        memory.Write(0x206, 0x00);
        source.Interrupts.SetByte(0xff0f, 0xff);
        source.Interrupts.SetByte(0xffff, 0x1f);

        for (var i = 0; i < ticks; i++)
        {
            source.Cpu.Tick();
        }

        var state = Capture(source.Cpu);
        var restored = CreateCpu(0x200, state);
        for (var address = 0; address <= 0xffff; address++)
        {
            restored.AddressSpace.SetByte(address, memory.Read(address));
        }
        for (var address = 0; address <= 0xffff; address++)
        {
            if (restored.Interrupts.Accepts(address))
            {
                restored.Interrupts.SetByte(address, memory.Read(address));
            }
        }

        for (var i = 0; i < 80; i++)
        {
            source.Cpu.Tick();
            restored.Cpu.Tick();
            Assert.Equal(source.Cpu.Registers.AF, restored.Cpu.Registers.AF);
            Assert.Equal(source.Cpu.Registers.BC, restored.Cpu.Registers.BC);
            Assert.Equal(source.Cpu.Registers.DE, restored.Cpu.Registers.DE);
            Assert.Equal(source.Cpu.Registers.HL, restored.Cpu.Registers.HL);
            Assert.Equal(source.Cpu.Registers.SP, restored.Cpu.Registers.SP);
            Assert.Equal(source.Cpu.Registers.PC, restored.Cpu.Registers.PC);
            Assert.True(source.Cpu.State == restored.Cpu.State,
                $"CPU-Zustand: erwartet {source.Cpu.State}, erhalten {restored.Cpu.State}; Opcode {source.Cpu.CurrentOpcode?.ToString() ?? "null"}");
            Assert.Equal(memory.Read(0x8000), restored.AddressSpace.GetByte(0x8000));
        }
    }

    [Fact]
    public void PopIntermediateContextRoundTripsAsSixteenBits()
    {
        var source = CreateCpu(0x200);
        var memory = (TestAddressSpace)source.AddressSpace;
        memory.Write(0x200, 0xc1); // POP BC
        memory.Write(0x4000, 0x34);
        memory.Write(0x4001, 0x12);
        source.Cpu.Registers.SP = 0x4000;
        for (var i = 0; i < 8; i++)
        {
            source.Cpu.Tick();
        }

        var restored = CreateCpu(0x200, Capture(source.Cpu));
        ((TestAddressSpace)restored.AddressSpace).Write(0x200, 0xc1);
        ((TestAddressSpace)restored.AddressSpace).Write(0x4000, 0x34);
        ((TestAddressSpace)restored.AddressSpace).Write(0x4001, 0x12);
        for (var i = 0; i < 8; i++)
        {
            source.Cpu.Tick();
            restored.Cpu.Tick();
        }

        Assert.Equal(source.Cpu.Registers.BC, restored.Cpu.Registers.BC);
        Assert.Equal(0x1234, restored.Cpu.Registers.BC);
    }

    [Fact]
    public void LoadsLegacyByteOpContext()
    {
        var source = CreateCpu(0x200);
        source.Cpu.Tick();
        var currentState = Capture(source.Cpu);
        BinaryPrimitives.WriteInt32LittleEndian(currentState.AsSpan(40), 2);
        var legacyState = new byte[currentState.Length - 3];
        Array.Copy(currentState, 0, legacyState, 0, 45);
        Array.Copy(currentState, 48, legacyState, 45, currentState.Length - 48);

        var restored = CreateCpu(0x200);
        restored.Cpu.LoadState(new StateReader(legacyState), legacyByteOpContext: true);

        Assert.Equal(source.Cpu.State, restored.Cpu.State);
        Assert.Equal(source.Cpu.Registers.PC, restored.Cpu.Registers.PC);
    }

    [Fact]
    public void RestoreRejectsInvalidCpuIndices()
    {
        var source = CreateCpu(0x200);
        var writer = new StateWriter();
        source.Cpu.SaveState(writer);
        var data = writer.ToArray();
        var stateOffset = 16;
        var operandIndexOffset = stateOffset + 4 * sizeof(int) + 2 * sizeof(int) + 2 * sizeof(long);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(operandIndexOffset), int.MaxValue);

        Assert.Throws<InvalidDataException>(() => source.Cpu.LoadState(new StateReader(data)));
    }

    private static byte[] Capture(Cpu cpu)
    {
        var writer = new StateWriter();
        cpu.SaveState(writer);
        return writer.ToArray();
    }

    [Fact]
    public void DoubleSpeedStateRestoresCyclesPerInstruction()
    {
        var source = CreateCpu(0x200);
        var memory = (TestAddressSpace)source.AddressSpace;
        memory.Write(0x200, 0x00);
        source.Speed.SetByte(0xff4d, 0x01);
        Assert.True(source.Speed.OnStop());

        var writer = new StateWriter();
        source.Speed.SaveState(writer);
        source.Cpu.SaveState(writer);
        var stateReader = new StateReader(writer.ToArray());

        var restored = CreateCpu(0x200);
        restored.Speed.LoadState(new StateReader(stateReader.ReadBytes(2)));
        restored.Cpu.LoadState(new StateReader(stateReader.ReadBytes(stateReader.Remaining)));

        Assert.Equal(2, restored.Speed.GetSpeedMode());
        for (var i = 0; i < 8; i++)
        {
            source.Cpu.Tick();
            restored.Cpu.Tick();
            Assert.Equal(source.Cpu.State, restored.Cpu.State);
            Assert.Equal(source.Cpu.Registers.PC, restored.Cpu.Registers.PC);
        }
    }

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(0x1f, true, false)]
    [InlineData(0xe0, false, true)]
    public void InterruptStateRoundTripsValidDelayedIme(int flags, bool enable, bool disable)
    {
        var source = new InterruptManager(true);
        if (enable)
        {
            source.EnableInterrupts(true);
        }

        if (disable)
        {
            source.DisableInterrupts(true);
        }

        source.SetByte(0xff0f, flags);
        source.SetByte(0xffff, 0x1f);
        var writer = new StateWriter();
        source.SaveState(writer);
        var restored = new InterruptManager(true);
        restored.LoadState(new StateReader(writer.ToArray()));

        Assert.Equal(source.GetByte(0xff0f), restored.GetByte(0xff0f));
        Assert.Equal(source.GetByte(0xffff), restored.GetByte(0xffff));
        Assert.Equal(source.IsIme(), restored.IsIme());
        for (var i = 0; i < 3; i++)
        {
            source.OnInstructionFinished();
            restored.OnInstructionFinished();
            Assert.Equal(source.IsIme(), restored.IsIme());
        }
    }

    [Fact]
    public void InterruptStateRejectsContradictoryDelays()
    {
        var writer = new StateWriter();
        writer.WriteBool(false);
        writer.WriteByte(0xff);
        writer.WriteByte(0x1f);
        writer.WriteInt32(0);
        writer.WriteInt32(0);

        Assert.Throws<InvalidDataException>(() =>
            new InterruptManager(true).LoadState(new StateReader(writer.ToArray())));
    }

    private static TestCpu CreateCpu(int pc, byte[]? state = null)
    {
        var memory = new TestAddressSpace();
        memory.Write(0xff0f, 0xff);
        memory.Write(0xffff, 0);
        var interrupts = new InterruptManager(true);
        var speed = new SpeedMode();
        var dma = new Dma(memory, new Ram(0xfe00, 0xa0), speed);
        var gpu = new Gpu(new NullDisplay(), interrupts, dma, new Ram(0xfe00, 0xa0), true);
        var cpu = new Cpu(memory, interrupts, gpu, new NullDisplay(), speed);
        cpu.Registers.PC = pc;
        if (state != null)
        {
            cpu.LoadState(new StateReader(state));
        }

        return new TestCpu(cpu, memory, interrupts, speed);
    }

    private sealed record TestCpu(Cpu Cpu, IAddressSpace AddressSpace, InterruptManager Interrupts,
        SpeedMode Speed);

    private sealed class TestAddressSpace : IAddressSpace
    {
        private readonly int[] _memory = new int[0x10000];

        public bool Accepts(int address) => true;
        public void SetByte(int address, int value) => _memory[address] = value;
        public int GetByte(int address) => _memory[address];
        public void Write(int address, int value) => _memory[address] = value;
        public int Read(int address) => _memory[address];
    }
}
