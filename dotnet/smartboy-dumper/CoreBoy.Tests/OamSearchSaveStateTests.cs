using CoreBoy.gpu;
using CoreBoy.gpu.phase;
using CoreBoy.memory;
using CoreBoy.state;

namespace CoreBoy.Tests;

public sealed class OamSearchSaveStateTests
{
    [Fact]
    public void RestoresCompletedOamSearch()
    {
        var registers = new MemoryRegisters(GpuRegister.Values().ToArray());
        var lcdc = new Lcdc();
        var source = new OamSearch(new Ram(0xfe00, 0xa0), lcdc, registers).Start();
        for (var i = 0; i < 80; i++)
        {
            source.Tick();
        }

        var writer = new StateWriter();
        source.SaveState(writer);

        var restored = new OamSearch(new Ram(0xfe00, 0xa0), new Lcdc(),
            new MemoryRegisters(GpuRegister.Values().ToArray()));
        restored.LoadState(new StateReader(writer.ToArray()));

        Assert.Equal(source.GetSpriteCount(), restored.GetSpriteCount());
    }
}
