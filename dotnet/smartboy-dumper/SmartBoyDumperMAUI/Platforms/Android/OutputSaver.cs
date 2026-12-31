using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Android.Content;
using Android.Provider;
using AndroidX.DocumentFile.Provider;

namespace SmartBoyDumperMAUI.Platforms.Android
{
    public static class OutputSaver
    {
        private static readonly string[] RomExtensions = { ".gb", ".gbc", ".bin" };

        /// <summary>Unterordner in Downloads, den die App ohne Berechtigungen über MediaStore beschreibt.</summary>
        public const string DefaultFolderName = "SmartBoyDumper";

        private static readonly string DownloadsDirectory =
            global::Android.OS.Environment.DirectoryDownloads!.TrimEnd('/');

        public static string DefaultRelativePath => DownloadsDirectory + "/" + DefaultFolderName;

        public static string DefaultDisplayPath => $"Download/{DefaultFolderName}";

        private static byte[] GetHash(Stream stream) => SHA256.HashData(stream);

        private static bool IsRom(string fileName) =>
            RomExtensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

        private static bool HasSameContent(Context context, global::Android.Net.Uri uri, byte[] sourceHash)
        {
            using var input = context.ContentResolver!.OpenInputStream(uri);
            return input != null && CryptographicOperations.FixedTimeEquals(sourceHash, GetHash(input));
        }

        /// <summary>Speichert dialogfrei in Download/SmartBoyDumper (Standardverhalten).</summary>
        public static (string DisplayPath, global::Android.Net.Uri Uri) SaveToDownloads(
            Context context, string sourcePath, string mimeType = "application/octet-stream")
        {
            var fileName = Path.GetFileName(sourcePath);
            var resolver = context.ContentResolver!;

            if (IsRom(fileName))
            {
                var sourceInfo = new FileInfo(sourcePath);
                byte[] sourceHash;
                using (var source = File.OpenRead(sourcePath))
                    sourceHash = GetHash(source);

                var downloadsCollection = MediaStore.Downloads.GetContentUri(MediaStore.VolumeExternal)!;
                using var cursor = resolver.Query(downloadsCollection,
                    new[] { MediaStore.MediaColumns.Id, MediaStore.MediaColumns.DisplayName,
                            MediaStore.MediaColumns.RelativePath },
                    $"{MediaStore.MediaColumns.Size}=?",
                    new[] { sourceInfo.Length.ToString() },
                    null);

                if (cursor != null)
                {
                    int idColumn = cursor.GetColumnIndexOrThrow(MediaStore.MediaColumns.Id);
                    int nameColumn = cursor.GetColumnIndexOrThrow(MediaStore.MediaColumns.DisplayName);
                    int relativePathColumn = cursor.GetColumnIndexOrThrow(MediaStore.MediaColumns.RelativePath);
                    while (cursor.MoveToNext())
                    {
                        var existingName = cursor.GetString(nameColumn);
                        var existingDirectory = cursor.GetString(relativePathColumn)?.TrimEnd('/');
                        if (!IsRom(existingName) || existingDirectory != DefaultRelativePath)
                            continue;

                        var existingUri = ContentUris.WithAppendedId(downloadsCollection, cursor.GetLong(idColumn));
                        if (HasSameContent(context, existingUri, sourceHash!))
                            return ($"{DefaultDisplayPath}/{existingName}", existingUri);
                    }
                }
            }

            var values = new ContentValues();
            values.Put(MediaStore.MediaColumns.DisplayName, fileName);
            values.Put(MediaStore.MediaColumns.MimeType, mimeType);
            values.Put(MediaStore.MediaColumns.RelativePath, DefaultRelativePath);

            var collection = MediaStore.Downloads.GetContentUri(MediaStore.VolumeExternal)!;
            var itemUri = resolver.Insert(collection, values)
                ?? throw new IOException($"Could not create entry in {DefaultDisplayPath}.");

            using (var output = resolver.OpenOutputStream(itemUri))
            using (var input = File.OpenRead(sourcePath))
            {
                input.CopyTo(output!);
            }

            return ($"{DefaultDisplayPath}/{fileName}", itemUri);
        }

        /// <summary>Speichert in einem vom Nutzer gewählten, persistenten Ordner (SAF).</summary>
        public static (string DisplayPath, global::Android.Net.Uri Uri) SaveToCustomFolder(
            Context context, string sourcePath, global::Android.Net.Uri treeUri, string mimeType = "application/octet-stream")
        {
            var fileName = Path.GetFileName(sourcePath);

            var dir = DocumentFile.FromTreeUri(context, treeUri)
                ?? throw new IOException("Folder is no longer accessible. Please select it again.");

            if (IsRom(fileName))
            {
                byte[] sourceHash;
                using (var source = File.OpenRead(sourcePath))
                    sourceHash = GetHash(source);

                foreach (var existing in dir.ListFiles())
                {
                    if (!IsRom(existing.Name ?? string.Empty) ||
                        !HasSameContent(context, existing.Uri, sourceHash))
                        continue;

                    return ($"{dir.Name ?? "Custom folder"}/{existing.Name}", existing.Uri);
                }
            }

            // Vorhandene Datei mit gleichem Namen ersetzen
            dir.FindFile(fileName)?.Delete();

            var newFile = dir.CreateFile(mimeType, fileName)
                ?? throw new IOException("Could not create file in the selected folder.");

            using (var output = context.ContentResolver!.OpenOutputStream(newFile.Uri))
            using (var input = File.OpenRead(sourcePath))
            {
                input.CopyTo(output!);
            }

            var folderName = dir.Name ?? "Custom folder";
            return ($"{folderName}/{fileName}", newFile.Uri);
        }

        /// <summary>Menschenlesbarer Name eines Ordners für die Anzeige in der UI.</summary>
        public static string GetFolderDisplayName(Context context, global::Android.Net.Uri treeUri)
        {
            var dir = DocumentFile.FromTreeUri(context, treeUri);
            return dir?.Name ?? "Selected folder";
        }
    }
}