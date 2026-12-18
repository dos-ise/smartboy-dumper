using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Hardware.Usb;
using Android.Views;
using SmartBoyDumperMAUI.Platforms.Android;
using GbButton = CoreBoy.controller.Button;

namespace SmartBoyDumperMAUI;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter(new[] { UsbManager.ActionUsbDeviceAttached })]
[MetaData(UsbManager.ActionUsbDeviceAttached, Resource = "@xml/device_filter")]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        FolderPickerHelper.HandleResult(requestCode, resultCode, data);
    }

    // Der Hyperkin SmartBoy wird als "NES PC Game Pad" HID-Controller erkannt.
    // Seine physischen Tasten kommen als Android-KeyEvents an und werden hier
    // an den aktuell laufenden Emulator-Controller weitergereicht.
    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        var button = MapSmartBoyKey(keyCode);
        if (button != null && MauiController.Current != null)
        {
            MauiController.Current.Press(button);
            return true;
        }

        return base.OnKeyDown(keyCode, e);
    }

    public override bool OnKeyUp(Keycode keyCode, KeyEvent? e)
    {
        var button = MapSmartBoyKey(keyCode);
        if (button != null && MauiController.Current != null)
        {
            MauiController.Current.Release(button);
            return true;
        }

        return base.OnKeyUp(keyCode, e);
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
            default:
                Android.Util.Log.Info("SmartBoy", $"Unmapped key: {keyCode}");
                return null;
        }
    }
}
