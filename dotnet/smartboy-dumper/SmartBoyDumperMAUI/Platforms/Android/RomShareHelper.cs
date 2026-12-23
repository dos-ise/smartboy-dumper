using Android.App;

namespace SmartBoyDumperMAUI.Platforms.Android
{
    public static class RomShareHelper
    {
        public static void ShareRom(Activity activity, string romPath, global::Android.Net.Uri? savedUri)
        {
            ShareSheet.Show(activity, romPath, savedUri);
        }
    }
}
