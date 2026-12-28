using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;

namespace CoreBoy.memory.cart.battery
{
    // Liest/schreibt das rohe SRAM-Format (<rom>.sav), wie es der
    // Smartboy-Dumper erzeugt. RTC-Daten liegen optional in <rom>.sav.rtc:
    // Magic, Version, Datenanzahl, SRAM-Länge, SRAM-SHA-256 und 25 Int64-Werte
    // (little endian). Der Hash verhindert, dass ein Sidecar zu anderem SRAM
    // gehört. Fehlende oder ungültige Sidecar-Daten werden ignoriert.
    public class RawBattery : IBattery
    {
        private static readonly byte[] RtcMagic = { (byte)'C', (byte)'B', (byte)'R', (byte)'T' };
        private const ushort RtcVersion = 1;
        private const int RtcDataLength = 25;
        private const int RtcHashLength = 32;
        private const int RtcHeaderLength = 46;
        private const int RtcFileLength = RtcHeaderLength + RtcDataLength * 8;

        private readonly FileInfo _saveFile;
        private readonly FileInfo _rtcFile;

        public RawBattery(string romFullPath)
        {
            _saveFile = new FileInfo(Path.ChangeExtension(romFullPath, ".sav"));
            _rtcFile = new FileInfo(_saveFile.FullName + ".rtc");
        }

        public void LoadRam(int[] ram)
        {
            var bytes = ReadSaveBytes();
            if (bytes == null)
            {
                return;
            }

            LoadRamBytes(ram, bytes);
        }

        public void SaveRam(int[] ram)
        {
            WriteSaveBytes(ToSramBytes(ram));
        }

        public void LoadRamWithClock(int[] ram, long[] clockData)
        {
            var saveBytes = ReadSaveBytes();
            if (saveBytes != null)
            {
                LoadRamBytes(ram, saveBytes);
            }

            if (clockData == null)
            {
                return;
            }

            System.Array.Clear(clockData, 0, clockData.Length);
            if (saveBytes != null)
            {
                TryReadRtc(saveBytes, clockData);
            }
        }

        public void SaveRamWithClock(int[] ram, long[] clockData)
        {
            var saveBytes = ToSramBytes(ram);
            WriteSaveBytes(saveBytes);
            if (clockData == null || clockData.Length != RtcDataLength || clockData[12] != RtcVersion)
            {
                return;
            }

            WriteRtc(saveBytes, clockData);
        }

        private byte[]? ReadSaveBytes() => _saveFile.Exists
            ? File.ReadAllBytes(_saveFile.FullName)
            : null;

        private static void LoadRamBytes(int[] ram, byte[] bytes)
        {
            var n = System.Math.Min(ram.Length, bytes.Length);
            for (var i = 0; i < n; i++)
            {
                ram[i] = bytes[i];
            }
        }

        private static byte[] ToSramBytes(int[] ram)
        {
            var bytes = new byte[ram.Length];
            for (var i = 0; i < ram.Length; i++)
            {
                bytes[i] = (byte)(ram[i] & 0xff);
            }

            return bytes;
        }

        private void WriteSaveBytes(byte[] bytes)
        {
            var temporaryPath = _saveFile.FullName + ".tmp";
            File.WriteAllBytes(temporaryPath, bytes);
            File.Move(temporaryPath, _saveFile.FullName, true);
        }

        private bool TryReadRtc(byte[] saveBytes, long[] clockData)
        {
            if (clockData.Length != RtcDataLength || !_rtcFile.Exists)
            {
                return false;
            }

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(_rtcFile.FullName);
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }

            if (bytes.Length != RtcFileLength ||
                !bytes.AsSpan(0, RtcMagic.Length).SequenceEqual(RtcMagic) ||
                BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4, 2)) != RtcVersion ||
                BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(6, 4)) != RtcDataLength ||
                BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(10, 4)) != saveBytes.Length ||
                !bytes.AsSpan(RtcHeaderLength - RtcHashLength, RtcHashLength)
                    .SequenceEqual(SHA256.HashData(saveBytes)))
            {
                return false;
            }

            for (var i = 0; i < RtcDataLength; i++)
            {
                clockData[i] = BinaryPrimitives.ReadInt64LittleEndian(
                    bytes.AsSpan(RtcHeaderLength + i * 8, 8));
            }

            return true;
        }

        private void WriteRtc(byte[] saveBytes, long[] clockData)
        {
            var temporaryPath = _rtcFile.FullName + ".tmp";
            using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(RtcMagic);
                writer.Write(RtcVersion);
                writer.Write(RtcDataLength);
                writer.Write(saveBytes.Length);
                writer.Write(SHA256.HashData(saveBytes));
                foreach (var value in clockData)
                {
                    writer.Write(value);
                }
            }

            File.Move(temporaryPath, _rtcFile.FullName, true);
        }
    }
}
