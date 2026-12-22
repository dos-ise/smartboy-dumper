using System.Threading;
using CoreBoy;
using CoreBoy.memory.cart;
using CoreBoy.serial;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using GbButton = CoreBoy.controller.Button;

namespace SmartBoyDumperMAUI
{
    public partial class EmulatorPage : ContentPage
    {
        private string _romPath;
        private bool _frameLoaded;
        private MauiDisplay? _display;
        private MauiController? _controller;
        private MauiSoundOutput? _sound;
        private Gameboy? _gameboy;
        private CancellationTokenSource? _cts;
        private readonly GameboyDrawable _drawable;

        public EmulatorPage(string romPath)
        {
            InitializeComponent();
            NavigationPage.SetHasNavigationBar(this, false);
            _romPath = romPath;
            _drawable = new GameboyDrawable();
            Screen.Drawable = _drawable;
            WireControls();
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            MainActivity.SetImmersiveFullscreen(true);
            Screen.Drawable = _drawable;
            LoadFrame();
            StartEmulator();
        }

        private async void LoadFrame()
        {
            if (_frameLoaded)
            {
                return;
            }

            try
            {
                using var stream = await FileSystem.Current.OpenAppPackageFileAsync("gb_frame.png");
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer);
                _drawable.SetFrame(buffer.ToArray());
                _frameLoaded = true;
                Screen.Invalidate();
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("SmartBoy", $"Could not load frame: {ex}");
            }
        }

        protected override void OnDisappearing()
        {
            StopEmulator();
            MainActivity.SetImmersiveFullscreen(false);
            base.OnDisappearing();
        }

        private void StartEmulator()
        {
            if (_gameboy != null)
            {
                return;
            }

            try
            {
                var options = new GameboyOptions(_romPath);
                var cart = new Cartridge(options);
                _display = new MauiDisplay();
                _controller = new MauiController();
                MauiController.Current = _controller;
                _sound = new MauiSoundOutput();
                var sound = _sound;
                _gameboy = new Gameboy(options, cart, _display, _controller, sound, new NullSerialEndpoint());

                _display.OnFrameProduced += OnFrameProduced;

                _cts = new CancellationTokenSource();
                var token = _cts.Token;
                var display = _display;
                var gameboy = _gameboy;

                Task.Run(() =>
                {
                    try
                    {
                        display.Run(token);
                    }
                    catch (Exception ex)
                    {
                        Android.Util.Log.Error("SmartBoy", $"Display stopped: {ex}");
                    }
                }, token);
                Task.Run(() =>
                {
                    try
                    {
                        gameboy.Run(token);
                    }
                    catch (Exception ex)
                    {
                        Android.Util.Log.Error("SmartBoy", $"Emulation stopped: {ex}");
                    }
                }, token);

                Android.Util.Log.Info("SmartBoy", $"Emulator started: {_romPath}");
                StatusLabel.Text = "Running";
            }
            catch (Exception ex)
            {
                StatusLabel.Text = $"Error: {ex.Message}";
                _gameboy = null;
            }
        }

        private void StopEmulator(bool releaseDrawable = true)
        {
            _cts?.Cancel();
            _cts = null;

            if (_display != null)
            {
                _display.OnFrameProduced -= OnFrameProduced;
            }

            MauiController.Current = null;
            _controller = null;
            _sound?.Stop();
            _sound = null;
            _gameboy = null;
            _display = null;

            if (releaseDrawable)
            {
                Screen.Drawable = null;
                _drawable.Dispose();
                _frameLoaded = false;
            }
        }

        private void OnFrameProduced(object sender, int[] frameData)
        {
            var display = (MauiDisplay)sender;
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    if (ReferenceEquals(_display, display))
                    {
                        _drawable.SetPixels(frameData);
                        Screen.Invalidate();
                    }
                }
                catch (Exception)
                {
                    // Ein fehlerhafter Frame darf den Emulator nicht stoppen.
                }
                finally
                {
                    display.ReleaseFrame(frameData);
                }
            });
        }

        private async void OnCenterClicked(object? sender, EventArgs e)
        {
            try
            {
                var testRomPath = await BundledRom.PrepareTestRomAsync();
                StopEmulator(releaseDrawable: false);
                _romPath = testRomPath;
                StartEmulator();
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("SmartBoy", $"Could not load test ROM: {ex}");
                await DisplayAlertAsync("ROM error", ex.Message, "OK");
            }
        }

        private void WireControls()
        {
            Wire(BtnUp, GbButton.Up);
            Wire(BtnDown, GbButton.Down);
            Wire(BtnLeft, GbButton.Left);
            Wire(BtnRight, GbButton.Right);
            Wire(BtnA, GbButton.A);
            Wire(BtnB, GbButton.B);
            Wire(BtnStart, GbButton.Start);
            Wire(BtnSelect, GbButton.Select);
        }

        private void Wire(Button ui, GbButton gb)
        {
            ui.Pressed += (_, __) => _controller?.Press(gb);
            ui.Released += (_, __) => _controller?.Release(gb);
        }
    }
}
