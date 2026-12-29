using System;
using System.Collections.Generic;
using System.IO;

using System.Security.Cryptography;

namespace CoreBoy.state
{
    public static class SaveStateFormat
    {
        public const int Version = 1;
        public const int HeaderLength = 92;
        public const ushort SectionEnd = 0xFFFF;
        public const int MaxStateSize = 16 * 1024 * 1024;
        public const int MaxSectionSize = 4 * 1024 * 1024;

        public static readonly byte[] Magic = { (byte)'S', (byte)'B', (byte)'S', (byte)'V' };

        public const ushort SectionMeta = 0x0001;
        public const ushort SectionCpu = 0x0010;
        public const ushort SectionRegisters = 0x0011;
        public const ushort SectionInterrupts = 0x0012;
        public const ushort SectionSpeedMode = 0x0013;
        public const ushort SectionTimer = 0x0020;
        public const ushort SectionDma = 0x0021;
        public const ushort SectionHdma = 0x0022;
        public const ushort SectionMmu = 0x0030;
        public const ushort SectionGpu = 0x0040;
        public const ushort SectionPalettes = 0x0041;
        public const ushort SectionApu = 0x0050;
        public const ushort SectionSerial = 0x0060;
        public const ushort SectionCartridge = 0x0070;
        public const ushort SectionSram = 0x0071;
        public const ushort SectionRtc = 0x0072;

        public const string DamagedMessage = "The save state file is damaged.";
        public const string DifferentRomMessage = "This snapshot belongs to a different ROM.";
        public const string UnsupportedVersionMessage = "Unsupported save state version.";

        public static byte[] Write(SaveStateHeader header, Action<StateWriter> writeSections)
        {
            var writer = new StateWriter();
            header.Write(writer);
            writeSections(writer);
            var body = writer.ToArray();
            var hash = SHA256.HashData(body);
            writer.WriteUInt16(SectionEnd);
            writer.WriteInt32(hash.Length);
            writer.WriteBytes(hash);
            return writer.ToArray();
        }
    }

    public sealed class SaveStateHeader
    {
        public int Version { get; set; } = SaveStateFormat.Version;
        public int Flags { get; set; }
        public byte[] RomSha256 { get; set; } = new byte[32];
        public int RomSize { get; set; }
        public string Title { get; set; } = "";
        public int CartridgeType { get; set; }
        public int MapperId { get; set; }
        public int CgbFlag { get; set; }
        public long CreatedUtcTicks { get; set; }
        public long EmulatedTicks { get; set; }
        public long Reserved { get; set; }

        public void Write(StateWriter writer)
        {
            var hash = RomSha256 ?? new byte[32];
            if (hash.Length != 32)
            {
                throw new ArgumentException("ROM hash must be 32 bytes.", nameof(RomSha256));
            }

            writer.WriteBytes(SaveStateFormat.Magic);
            writer.WriteUInt16(checked((ushort)Version));
            writer.WriteUInt16(checked((ushort)SaveStateFormat.HeaderLength));
            writer.WriteInt32(Flags);
            writer.WriteBytes(hash);
            writer.WriteInt32(RomSize);
            writer.WriteString(Title, 16);
            writer.WriteByte(CartridgeType);
            writer.WriteByte(MapperId);
            writer.WriteByte(CgbFlag);
            writer.WriteByte(0);
            writer.WriteInt64(CreatedUtcTicks);
            writer.WriteInt64(EmulatedTicks);
            writer.WriteInt64(Reserved);
        }
    }

    public sealed class SaveStateFile
    {
        private readonly Dictionary<ushort, byte[]> _sections;

        private SaveStateFile(SaveStateHeader header, Dictionary<ushort, byte[]> sections)
        {
            Header = header;
            _sections = sections;
        }

        public SaveStateHeader Header { get; }

        public IReadOnlyDictionary<ushort, byte[]> Sections => _sections;

        public bool HasSection(ushort id) => _sections.ContainsKey(id);

        public StateReader OpenSection(ushort id)
        {
            if (!_sections.TryGetValue(id, out var payload))
            {
                throw new InvalidDataException(SaveStateFormat.DamagedMessage);
            }

            return new StateReader(payload);
        }

        public static SaveStateFile Parse(byte[] data)
        {
            if (data == null || data.Length < SaveStateFormat.HeaderLength + 8)
            {
                throw new InvalidDataException(SaveStateFormat.DamagedMessage);
            }

            if (data.Length > SaveStateFormat.MaxStateSize)
            {
                throw new InvalidDataException(SaveStateFormat.DamagedMessage);
            }

            var reader = new StateReader(data);
            var magic = reader.ReadBytes(4);
            if (!magic.AsSpan().SequenceEqual(SaveStateFormat.Magic))
            {
                throw new InvalidDataException(SaveStateFormat.DamagedMessage);
            }

            var version = reader.ReadUInt16();
            if (version != SaveStateFormat.Version)
            {
                throw new InvalidDataException(version > SaveStateFormat.Version
                    ? SaveStateFormat.UnsupportedVersionMessage
                    : SaveStateFormat.DamagedMessage);
            }

            var headerLength = reader.ReadUInt16();
            if (headerLength != SaveStateFormat.HeaderLength)
            {
                throw new InvalidDataException(SaveStateFormat.DamagedMessage);
            }

            var header = new SaveStateHeader
            {
                Version = version,
                Flags = reader.ReadInt32(),
                RomSha256 = reader.ReadBytes(32),
                RomSize = reader.ReadInt32(),
                Title = reader.ReadString(16),
                CartridgeType = reader.ReadByte(),
                MapperId = reader.ReadByte(),
                CgbFlag = reader.ReadByte()
            };
            reader.ReadByte();
            header.CreatedUtcTicks = reader.ReadInt64();
            header.EmulatedTicks = reader.ReadInt64();
            header.Reserved = reader.ReadInt64();

            if (header.RomSize < 0)
            {
                throw new InvalidDataException(SaveStateFormat.DamagedMessage);
            }

            var sections = new Dictionary<ushort, byte[]>();
            while (true)
            {
                var sectionStart = reader.Position;
                var id = reader.ReadUInt16();
                var length = reader.ReadInt32();
                if (length < 0 || length > SaveStateFormat.MaxSectionSize || length > reader.Remaining)
                {
                    throw new InvalidDataException(SaveStateFormat.DamagedMessage);
                }

                if (id == SaveStateFormat.SectionEnd)
                {
                    if (length != 32)
                    {
                        throw new InvalidDataException(SaveStateFormat.DamagedMessage);
                    }

                    var expectedHash = reader.ReadBytes(32);
                    if (!reader.IsAtEnd)
                    {
                        throw new InvalidDataException(SaveStateFormat.DamagedMessage);
                    }

                    var computedHash = SHA256.HashData(data.AsSpan(0, sectionStart));
                    if (!computedHash.AsSpan().SequenceEqual(expectedHash))
                    {
                        throw new InvalidDataException(SaveStateFormat.DamagedMessage);
                    }

                    break;
                }

                if (sections.ContainsKey(checked((ushort)id)))
                {
                    throw new InvalidDataException(SaveStateFormat.DamagedMessage);
                }

                sections[checked((ushort)id)] = reader.ReadBytes(length);
            }

            return new SaveStateFile(header, sections);

        }
    }
}
