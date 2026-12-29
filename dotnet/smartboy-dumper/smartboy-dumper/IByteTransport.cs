namespace smartboy_dumper
{
    public interface IByteTransport : IDisposable
    {
        byte ReadByte();
        void WriteBytes(byte[] data);
    }

    public interface ICancellableByteTransport : IByteTransport
    {
        void Cancel();
    }

    public interface ITimeoutByteTransport : IByteTransport
    {
        byte ReadByte(int timeoutMs);
    }

    public interface ICartridgeDumper : IDisposable
    {
        event EventHandler? CartridgeAwaited;
        event EventHandler<string>? RomNameDetected;
        event EventHandler<int>? RomSizeDetected;
        event EventHandler<int>? DumpProgressChanged;
        event EventHandler<string>? DumpCompleted;
        event EventHandler<string>? SaveCompleted;
        event EventHandler<string>? LogMessage;
        void Run();
    }
}