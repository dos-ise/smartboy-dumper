using Xunit.Abstractions;

namespace CoreBoy.Tests.Mooneye;

public sealed class MooneyeAcceptanceTests
{
    private readonly ITestOutputHelper _output;

    public MooneyeAcceptanceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    public static IEnumerable<object[]> AcceptanceRoms()
    {
        foreach (var name in MooneyeSuite.Roms.Keys.Where(name =>
                     name.StartsWith("acceptance/", StringComparison.OrdinalIgnoreCase)))
        {
            yield return [name];
        }
    }

    public static IEnumerable<object[]> EmulatorOnlyRoms()
    {
        foreach (var name in MooneyeSuite.Roms.Keys.Where(name =>
                     name.StartsWith("emulator-only/", StringComparison.OrdinalIgnoreCase)))
        {
            yield return [name];
        }
    }

    public static IEnumerable<object[]> MiscRoms()
    {
        foreach (var name in MooneyeSuite.Roms.Keys.Where(name =>
                     name.StartsWith("misc/", StringComparison.OrdinalIgnoreCase)))
        {
            yield return [name];
        }
    }

    [Theory]
    [MemberData(nameof(AcceptanceRoms))]
    public void Acceptance(string romName)
    {
        RunAndAssert(romName);
    }

    [Theory]
    [MemberData(nameof(EmulatorOnlyRoms))]
    public void EmulatorOnly(string romName)
    {
        RunAndAssert(romName);
    }

    [Theory]
    [MemberData(nameof(MiscRoms))]
    public void Misc(string romName)
    {
        RunAndAssert(romName);
    }

    private void RunAndAssert(string romName)
    {
        var model = MooneyeSuite.GetModel(romName);
        if (model == MooneyeModel.Skip)
        {
            _output.WriteLine($"{romName}: skipped (unsupported hardware model)");
            return;
        }


        var rom = new MooneyeRom(romName, MooneyeSuite.Roms[romName], model);
        var result = MooneyeTestRunner.Run(rom);
        _output.WriteLine($"{romName} [{model}]: {result}");
        Assert.True(result.Passed, $"{romName} [{model}] failed: {result}");
    }
}
