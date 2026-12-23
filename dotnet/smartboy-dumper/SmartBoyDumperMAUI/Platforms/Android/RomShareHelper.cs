using System;
using System.IO;
using Android.App;
using Android.Content;
using AndroidXFileProvider = AndroidX.Core.Content.FileProvider;

namespace SmartBoyDumperMAUI.Platforms.Android
{
    public static class RomShareHelper
    {
        private const string MimeType = "application/octet-stream";
        private const string CacheFolder = "share";

        public static void ShareRom(Activity activity, string romPath, global::Android.Net.Uri? savedUri)
        {
            if (!File.Exists(romPath))
            {
                throw new FileNotFoundException("ROM file no longer exists.", romPath);
            }

            var uri = savedUri ?? CreateCacheUri(activity, romPath);
            var fileName = Path.GetFileName(romPath);

            var sendIntent = new Intent(Intent.ActionSend);
            sendIntent.SetType(MimeType);
            sendIntent.PutExtra(Intent.ExtraStream, uri);
            sendIntent.ClipData = ClipData.NewUri(activity.ContentResolver, fileName, uri);
            sendIntent.AddFlags(ActivityFlags.GrantReadUriPermission);

            var chooser = Intent.CreateChooser(sendIntent, "Share ROM");
            activity.StartActivity(chooser);
        }

        private static global::Android.Net.Uri CreateCacheUri(Context context, string romPath)
        {
            var shareDir = Path.Combine(FileSystem.Current.CacheDirectory, CacheFolder);
            Directory.CreateDirectory(shareDir);

            foreach (var oldFile in Directory.EnumerateFiles(shareDir))
            {
                try
                {
                    File.Delete(oldFile);
                }
                catch (IOException)
                {
                    // Old cache files are best-effort cleanup.
                }
            }

            var fileName = Path.GetFileName(romPath);
            var cachePath = Path.Combine(shareDir, fileName);
            File.Copy(romPath, cachePath, overwrite: true);

            var authority = $"{context.PackageName}.fileProvider";
            return AndroidXFileProvider.GetUriForFile(context, authority, new Java.IO.File(cachePath));
        }
    }
}
