namespace SmartBoyDumperMAUI
{
    public partial class RomMenuView : ContentView
    {
        private static readonly Color OpenBackgroundColor = Color.FromArgb("#3A6FF7");
        private static readonly Color ClosedBackgroundColor = Color.FromArgb("#20232D");
        private static readonly Color OpenBorderColor = Color.FromArgb("#66FFFFFF");
        private static readonly Color ClosedBorderColor = Color.FromArgb("#29FFFFFF");

        private const string ClosedLabel = "☰  Menu";
        private const string OpenLabel = "✕  Close";

        private bool _isOpen;
        private bool _isBusy;

        public RomMenuView()
        {
            InitializeComponent();
        }

        public Button? ToggleButton { get; set; }

        public bool IsOpen => _isOpen;

        public bool EmulatorContext
        {
            get => SaveStatesMenuCard.IsVisible;
            set
            {
                SaveStatesMenuCard.IsVisible = value;
                MainViewMenuCard.IsVisible = value;
            }
        }

        public event EventHandler? SaveStatesRequested;

        public event EventHandler? MainViewRequested;

        public event EventHandler<string>? RomChosen;

        public async Task ToggleAsync()
        {
            if (_isBusy)
            {
                return;
            }

            if (_isOpen)
            {
                await CloseAsync();
            }
            else
            {
                await OpenAsync();
            }
        }

        public async Task OpenAsync()
        {
            _isOpen = true;
            RomMenuErrorCard.IsVisible = false;
            ApplyToggleState(isOpen: true);

            RomMenuOverlay.IsVisible = true;
            RomMenuOverlay.Opacity = 0;
            RomMenuSheet.TranslationY = -24;
            await Task.WhenAll(
                RomMenuOverlay.FadeTo(1, 180, Easing.CubicOut),
                RomMenuSheet.TranslateTo(0, 0, 180, Easing.CubicOut));
        }

        public async Task CloseAsync()
        {
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;
            ApplyToggleState(isOpen: false);
            RomMenuErrorCard.IsVisible = false;

            await Task.WhenAll(
                RomMenuOverlay.FadeTo(0, 150, Easing.CubicIn),
                RomMenuSheet.TranslateTo(0, -24, 150, Easing.CubicIn));
            RomMenuOverlay.IsVisible = false;
        }

        private void ApplyToggleState(bool isOpen)
        {
            if (ToggleButton == null)
            {
                return;
            }

            ToggleButton.Text = isOpen ? OpenLabel : ClosedLabel;
            ToggleButton.BackgroundColor = isOpen ? OpenBackgroundColor : ClosedBackgroundColor;
            ToggleButton.BorderColor = isOpen ? OpenBorderColor : ClosedBorderColor;
            ToggleButton.BorderWidth = 1;
            SemanticProperties.SetDescription(ToggleButton, isOpen ? "Close menu" : "Open menu");
            SemanticProperties.SetHint(ToggleButton, isOpen ? "Closes the ROM menu" : "Opens the ROM menu at the top of the screen");
        }

        private async void OnOverlayTapped(object? sender, TappedEventArgs e)
        {
            await CloseAsync();
        }

        private async void OnCloseMenuClicked(object? sender, EventArgs e)
        {
            await CloseAsync();
        }

        private async void OnTestRomMenuTapped(object? sender, TappedEventArgs e)
        {
            await LoadRomAsync(() => BundledRom.PrepareTestRomAsync());
        }

        private async void OnPickRomMenuTapped(object? sender, TappedEventArgs e)
        {
            await LoadRomAsync(RomStorage.PickAsync);
        }

        private async void OnSaveStatesMenuTapped(object? sender, TappedEventArgs e)
        {
            await CloseAsync();
            SaveStatesRequested?.Invoke(this, EventArgs.Empty);
        }

        private async void OnMainViewMenuTapped(object? sender, TappedEventArgs e)
        {
            if (_isBusy)
            {
                return;
            }

            await CloseAsync();
            MainViewRequested?.Invoke(this, EventArgs.Empty);
        }

        private async Task LoadRomAsync(Func<Task<string>> loadRom)
        {
            if (_isBusy)
            {
                return;
            }

            _isBusy = true;
            RomMenuErrorCard.IsVisible = false;
            RomMenuCancelButton.IsEnabled = false;

            try
            {
                var path = await loadRom();
                await CloseAsync();
                RomChosen?.Invoke(this, path);
            }
            catch (OperationCanceledException)
            {
                // User dismissed the file picker - keep the menu open.
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("SmartBoy", $"Could not load ROM: {ex}");
                RomMenuErrorLabel.Text = ex.Message;
                RomMenuErrorCard.IsVisible = true;
            }
            finally
            {
                _isBusy = false;
                RomMenuCancelButton.IsEnabled = true;
            }
        }
    }
}
