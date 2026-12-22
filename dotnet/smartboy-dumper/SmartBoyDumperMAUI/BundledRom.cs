namespace SmartBoyDumperMAUI
{
    public static class BundledRom
    {
        public const string BetterButtonAssetName = "better-button-test.gb";

        public static async Task<string> PrepareTestRomAsync()
        {
            var targetDir = Path.Combine(FileSystem.Current.AppDataDirectory, "roms");
            Directory.CreateDirectory(targetDir);
            var targetPath = Path.Combine(targetDir, BetterButtonAssetName);
            var tempPath = targetPath + ".tmp";

            using (var source = await FileSystem.Current.OpenAppPackageFileAsync(BetterButtonAssetName))
            using (var target = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await source.CopyToAsync(target);
            }

            File.Move(tempPath, targetPath, true);
            return targetPath;
        }
    }
}
