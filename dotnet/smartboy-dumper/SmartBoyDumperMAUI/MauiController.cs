using CoreBoy.controller;
using GbButton = CoreBoy.controller.Button;

namespace SmartBoyDumperMAUI
{
    public class MauiController : IController
    {
        private IButtonListener? _listener;

        public void SetButtonListener(IButtonListener listener)
        {
            _listener = listener;
        }

        public void Press(GbButton button) => _listener?.OnButtonPress(button);

        public void Release(GbButton button) => _listener?.OnButtonRelease(button);
    }
}
