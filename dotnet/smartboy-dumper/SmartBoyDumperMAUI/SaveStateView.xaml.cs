using System.IO;
using Microsoft.Maui.Graphics;

namespace SmartBoyDumperMAUI
{
    public partial class SaveStateView : ContentView
    {
        public event EventHandler<int>? SaveRequested;
        public event EventHandler<int>? LoadRequested;
        public event EventHandler? CloseRequested;

        private readonly Border[] _slots;
        private readonly Label[] _titles;
        private readonly Label[] _statuses;
        private readonly Label[] _playtimes;
        private readonly Image[] _thumbnails;
        private readonly Label[] _placeholders;
        private readonly Border[] _thumbnailFrames;
        private readonly Border[] _checks;
        private SaveStateInfo?[] _states = new SaveStateInfo?[4];
        private int _selectedSlot = 1;
        private bool _isOpen;
        private bool _busy;
        private bool _confirmOverwrite;
        private string? _romTitle;

        public SaveStateView()
        {
            InitializeComponent();
            _slots = new[] { Slot1, Slot2, Slot3, Slot4 };
            _titles = new[] { Slot1Title, Slot2Title, Slot3Title, Slot4Title };
            _statuses = new[] { Slot1Status, Slot2Status, Slot3Status, Slot4Status };
            _playtimes = new[] { Slot1Playtime, Slot2Playtime, Slot3Playtime, Slot4Playtime };
            _thumbnails = new[] { Slot1Thumbnail, Slot2Thumbnail, Slot3Thumbnail, Slot4Thumbnail };
            _placeholders = new[] { Slot1Placeholder, Slot2Placeholder, Slot3Placeholder, Slot4Placeholder };
            _thumbnailFrames = new[] { Slot1ThumbnailFrame, Slot2ThumbnailFrame, Slot3ThumbnailFrame, Slot4ThumbnailFrame };
            _checks = new[] { Slot1Check, Slot2Check, Slot3Check, Slot4Check };
            for (var i = 0; i < _slots.Length; i++)
            {
                var index = i;
                _slots[i].GestureRecognizers.Add(new TapGestureRecognizer
                {
                    Command = new Command(() => SelectSlot(index + 1))
                });
            }

            UpdateHeader();
            UpdateSlots(Array.Empty<SaveStateInfo>());
        }

        public bool IsOpen => _isOpen;
        public bool IsBusy => _busy;

        public void SetContext(string? romPath, string? romTitle)
        {
            _romTitle = romTitle;
            HideError();
            UpdateHeader();
            UpdateSlots(Array.Empty<SaveStateInfo>());
        }

        public async Task OpenAsync()
        {
            if (_isOpen) return;
            _isOpen = true;
            Overlay.IsVisible = true;
            Overlay.Opacity = 0;
            Sheet.TranslationY = -24;
            ErrorCard.IsVisible = false;
            ReturnToSlots();
            await Task.WhenAll(
                Overlay.FadeTo(1, 180, Easing.CubicOut),
                Sheet.TranslateTo(0, 0, 180, Easing.CubicOut));
        }

        public async Task CloseAsync()
        {
            if (!_isOpen) return;
            _isOpen = false;
            _busy = false;
            SlotsGrid.IsEnabled = true;
            SlotFooter.IsEnabled = true;
            ConfirmView.IsEnabled = true;
            CloseButton.IsEnabled = true;
            CancelConfirmButton.IsEnabled = true;
            BusySpinner.IsRunning = false;
            await Task.WhenAll(
                Overlay.FadeTo(0, 150, Easing.CubicIn),
                Sheet.TranslateTo(0, -24, 150, Easing.CubicIn));
            Overlay.IsVisible = false;
            ReturnToSlots();
        }

        public void SetBusy(bool busy, string message = "Saving…")
        {
            _busy = busy;
            SlotsGrid.IsEnabled = !busy;
            SlotFooter.IsEnabled = !busy;
            ConfirmView.IsEnabled = !busy;
            CloseButton.IsEnabled = !busy;
            CancelConfirmButton.IsEnabled = !busy;
            BusySpinner.IsRunning = busy;
            BusyLabel.Text = message;
            if (busy)
            {
                _confirmOverwrite = false;
                ConfirmView.IsVisible = false;
                SlotsView.IsVisible = true;
                UpdateHeader();
            }
            else
            {
                ReturnToSlots();
            }

            UpdateFooter();
        }

        public void ShowError(string message)
        {
            ErrorLabel.Text = message;
            ErrorCard.IsVisible = true;
        }

        public void HideError()
        {
            ErrorCard.IsVisible = false;
        }

        public void UpdateSlots(IReadOnlyList<SaveStateInfo> states)
        {
            for (var i = 0; i < _states.Length; i++)
            {
                _states[i] = null;
            }

            foreach (var state in states)
            {
                if (state.Slot >= 1 && state.Slot <= _states.Length)
                {
                    _states[state.Slot - 1] = state;
                }
            }

            UpdateSlotVisuals();
        }

        public async Task RefreshAsync(string romPath)
        {
            if (_busy) return;
            try
            {
                UpdateSlots(await SaveStateStore.LoadSlotsAsync(romPath));
                HideError();
            }
            catch (Exception ex)
            {
                ShowError($"Couldn't load save states. {ex.Message}");
            }
        }

        private void UpdateHeader()
        {
            SheetTitle.Text = "Save States";
            SheetSubtitle.Text = string.IsNullOrWhiteSpace(_romTitle) ? "Paused" : $"Paused · {_romTitle}";
        }

        private void SelectSlot(int slot)
        {
            if (_busy || ConfirmView.IsVisible) return;
            _selectedSlot = slot;
            UpdateSlotVisuals();
        }

        private void UpdateSlotVisuals()
        {
            for (var i = 0; i < _slots.Length; i++)
            {
                UpdateSlot(i + 1, _states[i]);
            }

            UpdateFooter();
        }

        private void UpdateSlot(int slotNumber, SaveStateInfo? state)
        {
            var index = slotNumber - 1;
            var selected = _selectedSlot == slotNumber;
            _slots[index].Stroke = Color.FromArgb(selected ? "#3A6FF7" : "#EEF0F5");
            _slots[index].StrokeThickness = selected ? 2 : 1.5;
            _slots[index].BackgroundColor = Color.FromArgb(selected ? "#F5F8FF" : "#FFFFFF");
            _checks[index].IsVisible = selected;
            _titles[index].Text = $"Slot {slotNumber}";

            ImageSource? thumbnail = null;
            if (state == null)
            {
                _statuses[index].Text = "Empty";
                _playtimes[index].IsVisible = false;
                SemanticProperties.SetDescription(_slots[index], $"Slot {slotNumber}, empty");
            }
            else if (state.Error != null)
            {
                _statuses[index].Text = "Unavailable";
                _playtimes[index].IsVisible = false;
                SemanticProperties.SetDescription(_slots[index], $"Slot {slotNumber}, unavailable. {state.Error}");
            }
            else
            {
                _statuses[index].Text = $"Saved · {state.CreatedUtc.ToLocalTime():HH:mm}";
                _playtimes[index].Text = FormatPlaytime(state.PlaySeconds);
                _playtimes[index].IsVisible = true;
                thumbnail = GetThumbnailSource(state.ThumbnailPath);
                SemanticProperties.SetDescription(_slots[index],
                    $"Slot {slotNumber}, saved at {state.CreatedUtc.ToLocalTime():HH:mm}, {FormatPlaytime(state.PlaySeconds)}");
            }

            _thumbnails[index].Source = thumbnail;
            _thumbnails[index].IsVisible = thumbnail != null;
            _placeholders[index].IsVisible = thumbnail == null;
            _thumbnailFrames[index].BackgroundColor = Color.FromArgb("#EEF1F8");
        }

        private void UpdateFooter()
        {
            var showSlots = !ConfirmView.IsVisible;
            SlotsView.IsVisible = showSlots;
            BusyFooter.IsVisible = _busy;
            SlotFooter.IsVisible = showSlots && !_busy;
            if (!showSlots || _busy) return;

            var state = _states[_selectedSlot - 1];
            var canLoad = state != null && state.Error == null;
            SaveButton.IsVisible = state == null;
            SaveButton.Text = $"Save to Slot {_selectedSlot}";
            LoadButton.IsVisible = state != null;
            LoadButton.IsEnabled = canLoad;
            OverwriteButton.IsVisible = state != null;
            OverwriteButton.IsEnabled = canLoad;
            SemanticProperties.SetDescription(SaveButton, $"Save to slot {_selectedSlot}");
            SemanticProperties.SetDescription(LoadButton, $"Load slot {_selectedSlot}");
            SemanticProperties.SetDescription(OverwriteButton, $"Overwrite slot {_selectedSlot}");
        }

        private static string FormatPlaytime(long playSeconds)
        {
            var totalMinutes = playSeconds / 60;
            var hours = totalMinutes / 60;
            var minutes = totalMinutes % 60;
            return hours > 0 ? $"{hours}h {minutes:00}m played" : $"{minutes}m played";
        }

        private static ImageSource? GetThumbnailSource(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            return ImageSource.FromStream(() => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
        }

        private void ShowConfirmView(SaveStateInfo state, bool overwrite)
        {
            if (_busy || state.Error != null) return;
            _confirmOverwrite = overwrite;
            SlotsView.IsVisible = false;
            ConfirmView.IsVisible = true;
            SlotFooter.IsVisible = false;
            BusyFooter.IsVisible = false;
            ErrorCard.IsVisible = false;
            SheetTitle.Text = overwrite ? $"Overwrite Slot {_selectedSlot}?" : $"Load Slot {_selectedSlot}?";
            SheetSubtitle.Text = overwrite
                ? $"This replaces the snapshot from {state.CreatedUtc.ToLocalTime():HH:mm}."
                : "Your current progress will be replaced. The in-game battery save is updated to this snapshot.";
            ConfirmSlotTitle.Text = $"Slot {_selectedSlot}";
            ConfirmSlotStatus.Text = $"Saved · {state.CreatedUtc.ToLocalTime():HH:mm}";
            ConfirmSlotPlaytime.Text = FormatPlaytime(state.PlaySeconds);
            ConfirmSlotPlaytime.IsVisible = true;
            ConfirmThumbnail.Source = GetThumbnailSource(state.ThumbnailPath);
            ConfirmThumbnail.IsVisible = ConfirmThumbnail.Source != null;
            ConfirmPlaceholder.IsVisible = !ConfirmThumbnail.IsVisible;
            ConfirmButton.Text = overwrite ? "Overwrite" : "Load";
            ConfirmButton.BackgroundColor = Color.FromArgb(overwrite ? "#E5484D" : "#3A6FF7");
            SemanticProperties.SetDescription(ConfirmButton, $"{ConfirmButton.Text} slot {_selectedSlot}");
        }

        private void ReturnToSlots()
        {
            _confirmOverwrite = false;
            ConfirmView.IsVisible = false;
            SlotsView.IsVisible = true;
            UpdateHeader();
            UpdateFooter();
        }

        private Task RequestCloseAsync()
        {
            if (_busy) return Task.CompletedTask;
            if (CloseRequested != null)
            {
                CloseRequested.Invoke(this, EventArgs.Empty);
                return Task.CompletedTask;
            }

            return CloseAsync();
        }

        private async void OnOverlayTapped(object? sender, TappedEventArgs e) => await RequestCloseAsync();

        private async void OnCloseClicked(object? sender, EventArgs e) => await RequestCloseAsync();

        private void OnSaveClicked(object? sender, EventArgs e)
        {
            if (_busy) return;
            var state = _states[_selectedSlot - 1];
            if (state == null)
            {
                SaveRequested?.Invoke(this, _selectedSlot);
            }
            else if (state.Error == null)
            {
                ShowConfirmView(state, true);
            }
        }

        private void OnLoadClicked(object? sender, EventArgs e)
        {
            if (_busy) return;
            var state = _states[_selectedSlot - 1];
            if (state == null || state.Error != null) return;
            ShowConfirmView(state, false);
        }

        private void OnOverwriteClicked(object? sender, EventArgs e)
        {
            if (_busy) return;
            var state = _states[_selectedSlot - 1];
            if (state != null && state.Error == null) ShowConfirmView(state, true);
        }

        private void OnConfirmClicked(object? sender, EventArgs e)
        {
            if (_busy) return;
            var state = _states[_selectedSlot - 1];
            if (state == null || state.Error != null) return;
            if (_confirmOverwrite)
            {
                SaveRequested?.Invoke(this, _selectedSlot);
            }
            else
            {
                LoadRequested?.Invoke(this, _selectedSlot);
            }
        }

        private void OnCancelConfirmClicked(object? sender, EventArgs e)
        {
            if (!_busy) ReturnToSlots();
        }
    }
}
