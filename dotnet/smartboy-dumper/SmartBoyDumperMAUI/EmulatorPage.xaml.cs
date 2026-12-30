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
        private string? _romTitle;
        private bool _saveStatesPaused;
        private MauiDisplay? _display;
        private MauiController? _controller;
        private MauiSoundOutput? _sound;
        private Gameboy? _gameboy;
        private CancellationTokenSource? _cts;
        private readonly GameboyDrawable _drawable;
        private readonly SemaphoreSlim _saveStateOperationLock = new(1, 1);
        private bool _isLeaving;

        public EmulatorPage(string romPath)
        {
            InitializeComponent();
            NavigationPage.SetHasNavigationBar(this, false);
            _romPath = romPath;
            _drawable = new GameboyDrawable();
            Screen.Drawable = _drawable;
            WireControls();
            RomMenu.ToggleButton = CenterButton;
            RomMenu.EmulatorContext = true;
            RomMenu.RomChosen += OnRomChosen;
            RomMenu.SaveStatesRequested += (_, __) => _ = ShowSaveStatesAsync();
            RomMenu.MainViewRequested += OnMainViewRequested;
            SaveStateSheet.SaveRequested += (_, slot) => _ = SaveSlotAsync(slot);
            SaveStateSheet.LoadRequested += (_, slot) => _ = LoadSlotAsync(slot);
            SaveStateSheet.CloseRequested += (_, __) => _ = CloseSaveStatesAsync();
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            _isLeaving = false;
            MainActivity.SetImmersiveFullscreen(true);
            Screen.Drawable = _drawable;
            StartEmulator();
        }

        protected override async void OnDisappearing()
        {
            if (SaveStateSheet.IsOpen && !SaveStateSheet.IsBusy)
            {
                await CloseSaveStatesAsync();
            }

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
                _romTitle = cart.Title;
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
            _saveStatesPaused = false;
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
            await RomMenu.ToggleAsync();
        }

        private async void OnRomChosen(object? sender, string path)
        {
            if (SaveStateSheet.IsOpen && !SaveStateSheet.IsBusy)
            {
                await CloseSaveStatesAsync();
            }

            StopEmulator(releaseDrawable: false);
            _saveStatesPaused = false;
            SaveStateSheet.SetContext(null, null);
            _romPath = path;
            StartEmulator();
        }

        private async void OnMainViewRequested(object? sender, EventArgs e)
        {
            if (_isLeaving)
            {
                return;
            }

            _isLeaving = true;

            if (SaveStateSheet.IsOpen && !SaveStateSheet.IsBusy)
            {
                await CloseSaveStatesAsync();
            }

            StopEmulator(releaseDrawable: false);
            if (Navigation.NavigationStack.Count > 1)
            {
                await Navigation.PopAsync();
            }
            else
            {
                _isLeaving = false;
            }
        }

        private async Task ShowSaveStatesAsync()
        {
            if (_gameboy == null || SaveStateSheet.IsOpen || SaveStateSheet.IsBusy) return;
            if (!await _saveStateOperationLock.WaitAsync(0))
            {
                return;
            }

            try
            {
                var gameboy = _gameboy;
                if (gameboy == null) return;

                SaveStateSheet.SetBusy(true, "Pausing…");
                await gameboy.PauseAsync();
                if (!ReferenceEquals(gameboy, _gameboy)) return;

                _saveStatesPaused = true;
                StatusLabel.Text = "Paused";
                SaveStateSheet.SetContext(_romPath, _romTitle);
                await SaveStateSheet.OpenAsync();
                SaveStateSheet.UpdateSlots(await SaveStateStore.LoadSlotsAsync(_romPath));
            }
            catch (Exception ex)
            {
                if (_saveStatesPaused && !SaveStateSheet.IsOpen)
                {
                    try
                    {
                        await ResumeSaveStatesAsync();
                    }
                    catch (Exception resumeException)
                    {
                        StatusLabel.Text = $"Error: {resumeException.Message}";
                        return;
                    }
                }

                if (SaveStateSheet.IsOpen)
                {
                    StatusLabel.Text = "Paused";
                    SaveStateSheet.ShowError($"Couldn't open save states. {ex.Message}");
                }
                else
                {
                    StatusLabel.Text = $"Error: {ex.Message}";
                }
            }
            finally
            {
                SaveStateSheet.SetBusy(false);
                _saveStateOperationLock.Release();
            }
        }

        private async Task SaveSlotAsync(int slot)
        {
            if (!await TryBeginSaveStateOperationAsync("Saving…")) return;
            var gameboy = _gameboy;
            try
            {
                if (gameboy == null || !_saveStatesPaused)
                {
                    throw new InvalidOperationException("The emulator is not paused.");
                }

                var state = await gameboy.CaptureSaveStateAsync();
                var thumbnail = await CaptureThumbnailAsync();
                await SaveStateStore.SaveAsync(_romPath, slot, state, thumbnail);
                SaveStateSheet.UpdateSlots(await SaveStateStore.LoadSlotsAsync(_romPath));
                StatusLabel.Text = "Paused";
            }
            catch (Exception ex)
            {
                SaveStateSheet.ShowError($"Couldn't save state. {ex.Message}");
            }
            finally
            {
                SaveStateSheet.SetBusy(false);
                _saveStateOperationLock.Release();
            }
        }

        private async Task LoadSlotAsync(int slot)
        {
            if (!await TryBeginSaveStateOperationAsync("Loading…")) return;
            try
            {
                var gameboy = _gameboy;
                if (gameboy == null || !_saveStatesPaused)
                {
                    throw new InvalidOperationException("The emulator is not paused.");
                }

                var state = await SaveStateStore.ReadAsync(_romPath, slot);
                await gameboy.RestoreSaveStateAsync(state);
                var loadedGameboy = _gameboy;
                var loaded = loadedGameboy != null && ReferenceEquals(gameboy, loadedGameboy);
                var closeRequested = loaded && SaveStateSheet.IsOpen;
                SaveStateSheet.SetBusy(false);
                if (closeRequested)
                {
                    await SaveStateSheet.CloseAsync();
                    try
                    {
                        await ResumeSaveStatesAsync();
                    }
                    catch (Exception ex)
                    {
                        StatusLabel.Text = $"Error: {ex.Message}";
                        _saveStatesPaused = true;
                    }
                }
            }
            catch (Exception ex)
            {
                SaveStateSheet.ShowError($"Couldn't load state. {ex.Message}");
            }
            finally
            {
                SaveStateSheet.SetBusy(false);
                _saveStateOperationLock.Release();
            }
        }

        private async Task CloseSaveStatesAsync()
        {
            if (!SaveStateSheet.IsOpen || SaveStateSheet.IsBusy) return;
            if (!await _saveStateOperationLock.WaitAsync(0)) return;
            try
            {
                await SaveStateSheet.CloseAsync();
                try
                {
                    await ResumeSaveStatesAsync();
                }
                catch (Exception ex)
                {
                    if (SaveStateSheet.IsOpen)
                    {
                        SaveStateSheet.ShowError($"Couldn't resume the emulator. {ex.Message}");
                    }
                    else
                    {
                        StatusLabel.Text = $"Error: {ex.Message}";
                    }
                }
            }
            catch (Exception ex)
            {
                SaveStateSheet.ShowError($"Couldn't close save states. {ex.Message}");
            }
            finally
            {
                _saveStateOperationLock.Release();
            }
        }

        private async Task<bool> TryBeginSaveStateOperationAsync(string message)
        {
            if (!SaveStateSheet.IsOpen || SaveStateSheet.IsBusy || !await _saveStateOperationLock.WaitAsync(0))
            {
                return false;
            }

            SaveStateSheet.SetBusy(true, message);
            return true;
        }

        private async Task ResumeSaveStatesAsync()
        {
            if (!_saveStatesPaused) return;
            var gameboy = _gameboy;
            if (gameboy == null) return;

            await gameboy.ResumeAsync();
            _saveStatesPaused = false;
            StatusLabel.Text = "Running";
        }

        private async Task<byte[]?> CaptureThumbnailAsync()
        {
            var display = _display;
            if (display?.TrySnapshotFrame(out var frame) != true) return null;

            return await Task.Run(() =>
            {
                using var bitmap = Android.Graphics.Bitmap.CreateBitmap(
                    MauiDisplay.DisplayWidth, MauiDisplay.DisplayHeight, Android.Graphics.Bitmap.Config.Argb8888!);
                bitmap.SetPixels(frame, 0, MauiDisplay.DisplayWidth, 0, 0,
                    MauiDisplay.DisplayWidth, MauiDisplay.DisplayHeight);
                using var stream = new MemoryStream();
                if (!bitmap.Compress(Android.Graphics.Bitmap.CompressFormat.Png, 100, stream))
                {
                    throw new IOException("Could not create the save-state thumbnail.");
                }

                return stream.ToArray();
            });
        }

        protected override bool OnBackButtonPressed()
        {
            if (SaveStateSheet.IsOpen)
            {
                MainThread.BeginInvokeOnMainThread(async () => await CloseSaveStatesAsync());
                return true;
            }

            if (RomMenu.IsOpen)
            {
                MainThread.BeginInvokeOnMainThread(async () => await RomMenu.CloseAsync());
                return true;
            }

            return base.OnBackButtonPressed();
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
