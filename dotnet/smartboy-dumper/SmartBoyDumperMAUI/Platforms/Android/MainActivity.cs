using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Hardware.Usb;
using Android.OS;
using Android.Views;
using SmartBoyDumperMAUI.Platforms.Android;
using GbButton = CoreBoy.controller.Button;

namespace SmartBoyDumperMAUI;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter(new[] { UsbManager.ActionUsbDeviceAttached })]
[MetaData(UsbManager.ActionUsbDeviceAttached, Resource = "@xml/device_filter")]
public class MainActivity : MauiAppCompatActivity
{
    // Wenn die App über einen Intent mit dem Extra "rom_path" gestartet wird
    // (z.B. zum Testen einer ROM), merken wir uns den Pfad hier, damit die
    // MainPage ihn beim Erscheinen laden kann.
    public static string? PendingRomPath { get; set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Vor base.OnCreate setzen, damit die MainPage.OnAppearing den Pfad
        // schon vorfindet (MAUI erstellt die Page innerhalb von base.OnCreate).
        PendingRomPath = Intent?.GetStringExtra("rom_path");
        base.OnCreate(savedInstanceState);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        FolderPickerHelper.HandleResult(requestCode, resultCode, data);
    }

    // Der Hyperkin SmartBoy wird als "NES PC Game Pad" HID-Controller erkannt.
    // Seine physischen Tasten kommen als Android-KeyEvents an. Wir fangen sie
    // hier in DispatchKeyEvent ab, BEVOR das Android-Focus-System sie für die
    // UI-Navigation (Menü/Dateiauswahl) konsumiert, und reichen sie an den
    // laufenden Emulator-Controller weiter.
    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e != null && MauiController.Current != null)
        {
            Android.Util.Log.Info("SmartBoy", $"Key: {e.Action} {e.KeyCode} repeat={e.RepeatCount}");

            var button = MapSmartBoyKey(e.KeyCode);
            if (button != null)
            {
                if (e.Action == KeyEventActions.Down)
                {
                    MauiController.Current.Press(button);
                }
                else if (e.Action == KeyEventActions.Up)
                {
                    MauiController.Current.Release(button);
                }
                return true;
            }
        }

        return base.DispatchKeyEvent(e);
    }

    private static GbButton? MapSmartBoyKey(Keycode keyCode)
    {
        switch (keyCode)
        {
            case Keycode.DpadUp: return GbButton.Up;
            case Keycode.DpadDown: return GbButton.Down;
            case Keycode.DpadLeft: return GbButton.Left;
            case Keycode.DpadRight: return GbButton.Right;
            case Keycode.ButtonA: return GbButton.A;
            case Keycode.ButtonB: return GbButton.B;
            case Keycode.ButtonC: return GbButton.Select;
            case Keycode.ButtonX: return GbButton.Start;
            case Keycode.ButtonY: return GbButton.Start;
            case Keycode.ButtonZ: return GbButton.Select;
            case Keycode.ButtonL1: return GbButton.Select;
            case Keycode.ButtonR1: return GbButton.Start;
            default: return null;
        }
    }
}
