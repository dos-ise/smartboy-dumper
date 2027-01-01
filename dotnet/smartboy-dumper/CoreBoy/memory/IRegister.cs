namespace CoreBoy.memory
{
    public interface IRegister
    {
        int Address { get; }
        RegisterType Type { get; }
    }

    internal interface IIndexedRegister : IRegister
    {
        int Index { get; set; }
    }
}