using System.Security.Cryptography;
using CoreBoy;
using CoreBoy.state;
using Microsoft.Maui.Storage;

namespace SmartBoyDumperMAUI
{
    public sealed class SaveStateInfo
    {
        public required int Slot { get; init; }
        public required string Path { get; init; }
        public required string ThumbnailPath { get; init; }
        public DateTime CreatedUtc { get; init; }
        public string Title { get; init; } = "";
        public long EmulatedTicks { get; init; }
        public long PlaySeconds => EmulatedTicks / Gameboy.TicksPerSec;
        public string? Error { get; init; }
    }

    public static class SaveStateStore
    {
        private const int SlotCount = 4;
        private static readonly SemaphoreSlim RomIdentityLock = new(1, 1);
        private static string? _cachedRomPath;
        private static RomIdentity? _cachedRomIdentity;

        private sealed record RomIdentity(string Path, long Length, DateTime LastWriteUtc, byte[] Hash);

        public static async Task<string> GetRomHashAsync(string romPath)
        {
            var identity = await GetRomIdentityAsync(romPath);
            return Convert.ToHexString(identity.Hash).ToLowerInvariant();
        }

        public static async Task<IReadOnlyList<SaveStateInfo>> LoadSlotsAsync(string romPath)
        {
            var identity = await GetRomIdentityAsync(romPath);
            var directory = GetSlotDirectory(identity);
            Directory.CreateDirectory(directory);
            var slots = new List<SaveStateInfo>(SlotCount);
            foreach (var path in Directory.EnumerateFiles(directory, "*.tmp"))
            {
                File.Delete(path);
            }

            for (var slot = 1; slot <= SlotCount; slot++)
            {
                var path = GetStatePath(identity, slot);
                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    var data = await File.ReadAllBytesAsync(path);
                    var state = SaveStateFile.Parse(data);
                    ValidateMetadata(state.Header, identity);
                    slots.Add(new SaveStateInfo
                    {
                        Slot = slot,
                        Path = path,
                        ThumbnailPath = GetThumbnailPath(identity, slot),
                        CreatedUtc = new DateTime(state.Header.CreatedUtcTicks, DateTimeKind.Utc),
                        Title = state.Header.Title,
                        EmulatedTicks = state.Header.EmulatedTicks
                    });
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    InvalidDataException or FormatException or OverflowException)
                {
                    slots.Add(new SaveStateInfo
                    {
                        Slot = slot,
                        Path = path,
                        ThumbnailPath = GetThumbnailPath(identity, slot),
                        Error = ex.Message
                    });
                }
            }

            return slots;
        }

        public static async Task<byte[]> ReadAsync(string romPath, int slot)
        {
            ValidateSlot(slot);
            var identity = await GetRomIdentityAsync(romPath);
            var data = await File.ReadAllBytesAsync(GetStatePath(identity, slot));
            var state = SaveStateFile.Parse(data);
            ValidateMetadata(state.Header, identity);
            return data;
        }

        public static async Task SaveAsync(string romPath, int slot, byte[] state, byte[]? thumbnail)
        {
            ValidateSlot(slot);
            var identity = await GetRomIdentityAsync(romPath);
            ValidateMetadata(SaveStateFile.Parse(state).Header, identity);
            var statePath = GetStatePath(identity, slot);
            var temporaryPath = statePath + ".tmp";
            await File.WriteAllBytesAsync(temporaryPath, state);

            var thumbnailPath = GetThumbnailPath(identity, slot);
            string? thumbnailTemporaryPath = null;
            if (thumbnail != null)
            {
                thumbnailTemporaryPath = thumbnailPath + ".tmp";
                await File.WriteAllBytesAsync(thumbnailTemporaryPath, thumbnail);
            }

            try
            {
                File.Move(temporaryPath, statePath, true);
                if (thumbnailTemporaryPath != null)
                {
                    File.Move(thumbnailTemporaryPath, thumbnailPath, true);
                }
                else if (File.Exists(thumbnailPath))
                {
                    File.Delete(thumbnailPath);
                }
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                if (thumbnailTemporaryPath != null && File.Exists(thumbnailTemporaryPath))
                {
                    File.Delete(thumbnailTemporaryPath);
                }
            }
        }

        private static async Task<RomIdentity> GetRomIdentityAsync(string romPath)
        {
            if (string.IsNullOrWhiteSpace(romPath))
            {
                throw new ArgumentException("A ROM path is required.", nameof(romPath));
            }

            var fullPath = Path.GetFullPath(romPath);
            await RomIdentityLock.WaitAsync();
            try
            {
                var file = new FileInfo(fullPath);
                var length = file.Length;
                var lastWriteUtc = file.LastWriteTimeUtc;
                if (_cachedRomIdentity != null &&
                    _cachedRomPath == fullPath &&
                    _cachedRomIdentity.Length == length &&
                    _cachedRomIdentity.LastWriteUtc == lastWriteUtc)
                {
                    return _cachedRomIdentity;
                }

                await using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
                var hash = await SHA256.HashDataAsync(stream);
                if (stream.Length != length || File.GetLastWriteTimeUtc(fullPath) != lastWriteUtc)
                {
                    throw new IOException("The ROM changed while it was being read. Please try again.");
                }

                var identity = new RomIdentity(fullPath, length, lastWriteUtc, hash);
                _cachedRomPath = fullPath;
                _cachedRomIdentity = identity;
                return identity;
            }
            finally
            {
                RomIdentityLock.Release();
            }
        }

        private static void ValidateSlot(int slot)
        {
            if (slot < 1 || slot > SlotCount)
            {
                throw new ArgumentOutOfRangeException(nameof(slot), slot, "Save state slots must be between 1 and 4.");
            }
        }

        private static void ValidateMetadata(SaveStateHeader header, RomIdentity identity)
        {
            if (header.RomSize != identity.Length ||
                !CryptographicOperations.FixedTimeEquals(header.RomSha256, identity.Hash) ||
                header.CreatedUtcTicks < DateTime.MinValue.Ticks ||
                header.CreatedUtcTicks > DateTime.MaxValue.Ticks ||
                header.EmulatedTicks < 0)
            {
                throw new InvalidDataException("The save state metadata is invalid or belongs to a different ROM.");
            }
        }

        private static string GetStatePath(RomIdentity identity, int slot) =>
            Path.Combine(GetSlotDirectory(identity), $"slot-{slot}.state");

        private static string GetThumbnailPath(RomIdentity identity, int slot) =>
            Path.Combine(GetSlotDirectory(identity), $"slot-{slot}.thumb.png");

        private static string GetSlotDirectory(RomIdentity identity)
        {
            var hash = Convert.ToHexString(identity.Hash).ToLowerInvariant();
            return Path.Combine(FileSystem.AppDataDirectory, "savestates", hash);
        }
    }
}
