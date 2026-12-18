using CoreBoy.controller;
using GbButton = CoreBoy.controller.Button;

namespace SmartBoyDumperMAUI
{
    public class MauiController : IController
    {
        // Referenz auf den aktuell laufenden Controller, damit die
        // Android-Plattform (MainActivity) die physischen SmartBoy-Tasten
        // direkt an den Emulator weiterreichen kann.
        public static MauiController? Current { get; set; }

        private IButtonListener? _listener;

        public void SetButtonListener(IButtonListener listener)
        {
            _listener = listener;
        }

        public void Press(GbButton button) => _listener?.OnButtonPress(button);

        public void Release(GbButton button) => _listener?.OnButtonRelease(button);
    }
}
