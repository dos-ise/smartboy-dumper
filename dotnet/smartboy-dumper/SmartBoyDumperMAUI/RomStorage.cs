using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;

namespace SmartBoyDumperMAUI
{
    internal static class RomStorage
    {
        public static async Task<string> PickAsync()
        {
            var result = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Select a Game Boy ROM (.gb or .gbc)",
                FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
                {
                    { DevicePlatform.Android, new[] { "application/octet-stream", "application/x-gameboy-rom", "*/*" } }
                })
            });

            if (result == null)
            {
                throw new OperationCanceledException();
            }

            using var stream = await result.OpenReadAsync();
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            var bytes = memory.ToArray();
            Validate(bytes);
            return Write(bytes);
        }

        public static string Decode(string base64)
        {
            var bytes = Convert.FromBase64String(base64);
            Validate(bytes);
            return Write(bytes);
        }

        public static string CopyFromPath(string sourcePath)
        {
            var fullSourcePath = Path.GetFullPath(sourcePath);
            var privatePath = Path.Combine(FileSystem.Current.AppDataDirectory, "roms", "final-rom.gb");
            if (string.Equals(fullSourcePath, Path.GetFullPath(privatePath), StringComparison.OrdinalIgnoreCase))
            {
                var bytes = File.ReadAllBytes(fullSourcePath);
                Validate(bytes);
                return privatePath;
            }

            using (var source = new FileStream(fullSourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var target = new FileStream(privatePath + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                source.CopyTo(target);
            }

            var bytesFromFile = File.ReadAllBytes(privatePath + ".tmp");
            Validate(bytesFromFile);
            File.Move(privatePath + ".tmp", privatePath, true);
            return privatePath;
        }

        public static string CopyFromContentUri(string uri)
        {
            var privatePath = Path.Combine(FileSystem.Current.AppDataDirectory, "roms", "final-rom.gb");
            using (var source = global::Android.App.Application.Context.ContentResolver.OpenInputStream(global::Android.Net.Uri.Parse(uri)))
            using (var target = new FileStream(privatePath + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                source!.CopyTo(target);
            }

            var bytes = File.ReadAllBytes(privatePath + ".tmp");
            Validate(bytes);
            File.Move(privatePath + ".tmp", privatePath, true);
            return privatePath;
        }

        public static string Write(byte[] bytes)
        {
            var privatePath = Path.Combine(FileSystem.Current.AppDataDirectory, "roms", "final-rom.gb");
            Directory.CreateDirectory(Path.GetDirectoryName(privatePath)!);
            File.WriteAllBytes(privatePath + ".tmp", bytes);
            File.Move(privatePath + ".tmp", privatePath, true);
            return privatePath;
        }

        public static void Validate(byte[] bytes)
        {
            if (bytes.Length < 0x150)
            {
                throw new InvalidDataException($"ROM is incomplete: {bytes.Length} bytes; at least 336 bytes are required.");
            }
        }
    }
}
