using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Hardware.Usb;
using Android.OS;
using Android.Views;
using AndroidX.Core.View;
using SmartBoyDumperMAUI.Platforms.Android;
using GbButton = CoreBoy.controller.Button;

namespace SmartBoyDumperMAUI;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ScreenOrientation = ScreenOrientation.Portrait, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter(new[] { UsbManager.ActionUsbDeviceAttached })]
[MetaData(UsbManager.ActionUsbDeviceAttached, Resource = "@xml/device_filter")]
public class MainActivity : MauiAppCompatActivity
{
    public static string? PendingRomPath { get; set; }
    public static string? PendingRomBase64 { get; set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        PendingRomPath = Intent?.GetStringExtra("rom_path");
        PendingRomBase64 = Intent?.GetStringExtra("rom_base64");
        base.OnCreate(savedInstanceState);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Intent = intent;
        PendingRomPath = intent?.GetStringExtra("rom_path");
        PendingRomBase64 = intent?.GetStringExtra("rom_base64");
    }

    private static bool _immersiveFullscreen;

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (!hasFocus || Window is null) return;

        var controller = WindowCompat.GetInsetsController(Window, Window.DecorView);
        controller.SystemBarsBehavior =
            WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;

        if (_immersiveFullscreen)
        {
            WindowCompat.SetDecorFitsSystemWindows(Window, false);
            controller.Hide(WindowInsetsCompat.Type.SystemBars());
        }
        else
        {
            controller.Hide(WindowInsetsCompat.Type.NavigationBars());
        }
    }

    // Vollbild (edge-to-edge) für den Emulator: Status- und Navigationsleiste
    // ausblenden und den Inhalt hinter die Systemleisten zeichnen lassen.
    public static void SetImmersiveFullscreen(bool enabled)
    {
        _immersiveFullscreen = enabled;

        var window = Platform.CurrentActivity?.Window;
        if (window is null) return;

        var controller = WindowCompat.GetInsetsController(window, window.DecorView);
        if (controller is null) return;

        if (enabled)
        {
            WindowCompat.SetDecorFitsSystemWindows(window, false);
            controller.SystemBarsBehavior =
                WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
            controller.Hide(WindowInsetsCompat.Type.SystemBars());
        }
        else
        {
            WindowCompat.SetDecorFitsSystemWindows(window, true);
            controller.Show(WindowInsetsCompat.Type.SystemBars());
            controller.Hide(WindowInsetsCompat.Type.NavigationBars());
        }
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

            // Der SmartBoy sendet zusammen mit den Gesichtstasten ein
            // "DpadCenter"-Geister-Event. Dieses konsumieren, ohne etwas zu
            // tun, damit es nicht an das Android-Focus-System fällt.
            if (e.KeyCode == Keycode.DpadCenter)
            {
                return true;
            }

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
            case Keycode.Button1: return GbButton.A;
            case Keycode.Button2: return GbButton.Start;
            case Keycode.Button3: return GbButton.Select;
            case Keycode.Button4: return GbButton.B;
            default: return null;
        }
    }
}
