using LibVLCSharp.Shared;
using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using System.Windows.Forms;

using VideoScheduler.Models;
using VideoScheduler.Mvvm;
using VideoScheduler.Services;
using VideoScheduler.Views;

using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace VideoScheduler.ViewModels
{
    public class MainViewModel : ObservableObject
    {
        private readonly DispatcherTimer _schedulerTimer;
        private readonly DispatcherTimer _fileCheckTimer;
        private readonly StorageService _storageService;
        private SystemConfiguration _config;

        private readonly Dictionary<string, PlaybackWindow> _activeWindows = new Dictionary<string, PlaybackWindow>();

        private LibVLC _libVlc;

        private MediaPlayer _internalPlayer = null!;
        private bool _isPlayingInternally = false;
        private string _currentInternalFilePath = string.Empty;
        private bool _internalFirstStartDone = false; // Отслеживает первый запуск для эффекта Fade

        private string _statusText = "IDLE - Ожидание расписания";
        private int _volume;
        private bool _runAtStartup;
        private bool _useFadeEffect;
        private int _imageDurationSeconds;

        private double _playbackProgress;
        private string _currentTimeText = "00:00:00";
        private string _remainingTimeText = "00:00:00";

        public ObservableCollection<ScheduleItem> Schedules { get; set; }
        public ObservableCollection<Screen> AvailableMonitors { get; set; }
        public Dictionary<DayOfWeek, string> DaysOfWeek { get; set; }

        public MediaPlayer InternalPlayer { get => _internalPlayer; set { _internalPlayer = value; OnPropertyChanged(); } }

        public string StatusText { get => _statusText; set { _statusText = value; OnPropertyChanged(); } }
        public double PlaybackProgress { get => _playbackProgress; set { _playbackProgress = value; OnPropertyChanged(); } }
        public string CurrentTimeText { get => _currentTimeText; set { _currentTimeText = value; OnPropertyChanged(); } }
        public string RemainingTimeText { get => _remainingTimeText; set { _remainingTimeText = value; OnPropertyChanged(); } }

        public int Volume
        {
            get => _volume;
            set
            {
                _volume = value;
                OnPropertyChanged();
                _config.Volume = value;
                SaveConfigAsync();
                foreach (var window in _activeWindows.Values) window.SetVolume(_volume);
                if (InternalPlayer != null && _isPlayingInternally) InternalPlayer.Volume = _volume;
            }
        }

        public bool RunAtStartup
        {
            get => _runAtStartup;
            set
            {
                _runAtStartup = value;
                OnPropertyChanged();
                _config.RunAtStartup = value;
                SaveConfigAsync();
                SetAutoStart(value);
            }
        }

        public bool UseFadeEffect
        {
            get => _useFadeEffect;
            set
            {
                _useFadeEffect = value;
                OnPropertyChanged();
                _config.UseFadeEffect = value;
                SaveConfigAsync();
            }
        }

        public int ImageDurationSeconds
        {
            get => _imageDurationSeconds;
            set
            {
                _imageDurationSeconds = value;
                OnPropertyChanged();
                _config.ImageDurationSeconds = value;
                SaveConfigAsync();
            }
        }

        public bool AutoChangeImages
        {
            get => _config.AutoChangeImages;
            set
            {
                _config.AutoChangeImages = value;
                OnPropertyChanged();
                SaveConfigAsync();
            }
        }

        public bool AutoPlayNext
        {
            get => _config.AutoPlayNext;
            set
            {
                _config.AutoPlayNext = value;
                OnPropertyChanged();
                SaveConfigAsync();
            }
        }

        public RelayCommand AddFileCommand { get; }
        public RelayCommand AddFolderCommand { get; }
        public RelayCommand RemoveScheduleCommand { get; }
        public RelayCommand KillSwitchCommand { get; }
        public RelayCommand TestPlayCommand { get; }
        public RelayCommand StopPlayCommand { get; }
        public RelayCommand PausePlayCommand { get; }
        public RelayCommand CheckAllCommand { get; }
        public RelayCommand UncheckAllCommand { get; }
        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }

        private readonly string[] _supportedExtensions = { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" };

        public MainViewModel()
        {
            _libVlc = new LibVLC();

            _internalPlayer = new MediaPlayer(_libVlc);
            InternalPlayer = _internalPlayer;
            InternalPlayer.EndReached += InternalPlayer_EndReached;
            InternalPlayer.EncounteredError += InternalPlayer_EncounteredError;

            // ИСПРАВЛЕНИЕ AVI: Слушаем готовность воспроизведения
            InternalPlayer.Playing += InternalPlayer_Playing;

            _storageService = new StorageService();
            _storageService.LogEvent("=== ЗАПУСК ПРИЛОЖЕНИЯ ===");

            Schedules = new ObservableCollection<ScheduleItem>(_storageService.LoadSchedule());
            _config = _storageService.LoadConfig();

            _volume = _config.Volume;
            _runAtStartup = _config.RunAtStartup;
            _useFadeEffect = _config.UseFadeEffect;
            _imageDurationSeconds = _config.ImageDurationSeconds > 0 ? _config.ImageDurationSeconds : 10;

            AvailableMonitors = new ObservableCollection<Screen>(Screen.AllScreens);

            DaysOfWeek = new Dictionary<DayOfWeek, string>
            {
                { System.DayOfWeek.Monday, "Понедельник" }, { System.DayOfWeek.Tuesday, "Вторник" },
                { System.DayOfWeek.Wednesday, "Среда" }, { System.DayOfWeek.Thursday, "Четверг" },
                { System.DayOfWeek.Friday, "Пятница" }, { System.DayOfWeek.Saturday, "Суббота" },
                { System.DayOfWeek.Sunday, "Воскресенье" }
            };

            AddFileCommand = new RelayCommand(ExecuteAddFile);
            AddFolderCommand = new RelayCommand(ExecuteAddFolder);
            RemoveScheduleCommand = new RelayCommand(ExecuteRemoveSchedule);
            KillSwitchCommand = new RelayCommand(async (p) => await ExecuteKillSwitchAsync());
            CheckAllCommand = new RelayCommand((p) => SetAllActive(true));
            UncheckAllCommand = new RelayCommand((p) => SetAllActive(false));

            MoveUpCommand = new RelayCommand(ExecuteMoveUp);
            MoveDownCommand = new RelayCommand(ExecuteMoveDown);

            TestPlayCommand = new RelayCommand(async (p) =>
            {
                if (p is ScheduleItem item)
                {
                    if (_activeWindows.ContainsKey(item.TargetMonitorId))
                    {
                        var window = _activeWindows[item.TargetMonitorId];

                        if (window.CurrentFilePath == item.FilePath || (item.IsFolder && window.CurrentFilePath.StartsWith(item.FilePath)))
                        {
                            window.TogglePause();
                        }
                        else
                        {
                            window.PlayNewFile(item.FilePath);
                        }
                    }
                    else if (_isPlayingInternally && _currentInternalFilePath == item.FilePath)
                    {
                        if (InternalPlayer.IsPlaying) InternalPlayer.Pause();
                        else InternalPlayer.Play();
                    }
                    else
                    {
                        _internalFirstStartDone = false; // Сброс для Fade
                        StartPlayback(item);
                    }
                }
            });

            PausePlayCommand = new RelayCommand((p) =>
            {
                if (p is ScheduleItem item)
                {
                    if (_activeWindows.ContainsKey(item.TargetMonitorId))
                    {
                        _activeWindows[item.TargetMonitorId].TogglePause();
                    }
                    else if (_isPlayingInternally && _currentInternalFilePath == item.FilePath)
                    {
                        if (InternalPlayer.IsPlaying) InternalPlayer.Pause();
                    }
                }
            });

            StopPlayCommand = new RelayCommand(async (p) =>
            {
                if (p is ScheduleItem item)
                {
                    if (_activeWindows.ContainsKey(item.TargetMonitorId))
                    {
                        await _activeWindows[item.TargetMonitorId].StopWithFadeAsync();
                        _activeWindows.Remove(item.TargetMonitorId);
                    }
                    else if (_isPlayingInternally && _currentInternalFilePath == item.FilePath)
                    {
                        InternalPlayer.EndReached -= InternalPlayer_EndReached;
                        if (UseFadeEffect) await FadeInternalVolumeAsync(InternalPlayer.Volume, 0, 1000);
                        InternalPlayer.Stop();
                        InternalPlayer.EndReached += InternalPlayer_EndReached;
                        _isPlayingInternally = false;
                        _currentInternalFilePath = string.Empty;
                        _internalFirstStartDone = false;
                    }
                    if (_activeWindows.Count == 0 && !_isPlayingInternally) StatusText = "IDLE - Ожидание расписания";
                }
            });

            SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;

            _schedulerTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _schedulerTimer.Tick += SchedulerTimer_Tick;
            _schedulerTimer.Start();

            _fileCheckTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _fileCheckTimer.Tick += (s, e) => CheckFilesExistenceAsync();
            _fileCheckTimer.Start();
        }

        public void DisposeAllResources()
        {
            _storageService.LogEvent("=== ЗАВЕРШЕНИЕ РАБОТЫ ПРИЛОЖЕНИЯ ===");
            _schedulerTimer.Stop();
            _fileCheckTimer.Stop();

            foreach (var window in _activeWindows.Values.ToList())
            {
                try { window.Close(); } catch { }
            }

            if (InternalPlayer != null)
            {
                InternalPlayer.Playing -= InternalPlayer_Playing;
                InternalPlayer.EndReached -= InternalPlayer_EndReached;
                InternalPlayer.EncounteredError -= InternalPlayer_EncounteredError;
                InternalPlayer.Dispose();
            }

            if (_libVlc != null)
            {
                _libVlc.Dispose();
            }
        }

        // Вызывается автоматически, когда аудио/видео поток точно открылся (Решает проблему с AVI)
        private void InternalPlayer_Playing(object? sender, EventArgs e)
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                bool isImage = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" }.Contains(Path.GetExtension(_currentInternalFilePath).ToLower());

                if (UseFadeEffect && !_internalFirstStartDone && !isImage)
                {
                    InternalPlayer.Volume = 0;
                    _isPlayingInternally = true;
                    _ = FadeInternalVolumeAsync(0, Volume, 1500);
                }
                else
                {
                    InternalPlayer.Volume = isImage ? 0 : Volume;
                    _isPlayingInternally = true;
                }
                _internalFirstStartDone = true;
            });
        }

        private void InternalPlayer_EncounteredError(object? sender, EventArgs e)
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                _storageService.LogEvent("ОШИБКА: Внутренний плеер не смог воспроизвести файл (возможно, он поврежден).");
                StatusText = "ОШИБКА ФАЙЛА";
                _isPlayingInternally = false;
            });
        }

        private async void SaveConfigAsync()
        {
            var configCopy = _config;
            await Task.Run(() => _storageService.SaveConfig(configCopy));
        }

        private async void SaveScheduleAsync()
        {
            var snapshot = Schedules.ToList();
            await Task.Run(() => _storageService.SaveSchedule(snapshot));
        }

        private async void CheckFilesExistenceAsync()
        {
            var snapshot = Schedules.ToList();
            await Task.Run(() =>
            {
                foreach (var item in snapshot)
                {
                    bool exists = item.IsFolder ? Directory.Exists(item.FilePath) : File.Exists(item.FilePath);
                    if (item.IsFileExists != exists)
                    {
                        System.Windows.Application.Current.Dispatcher.Invoke(() => item.IsFileExists = exists);
                    }
                }
            });
        }

        public void MoveItem(ScheduleItem source, ScheduleItem target)
        {
            if (source == null || target == null || source == target) return;

            int oldIndex = Schedules.IndexOf(source);
            int newIndex = Schedules.IndexOf(target);

            if (oldIndex >= 0 && newIndex >= 0)
            {
                Schedules.Move(oldIndex, newIndex);
                SaveScheduleAsync();
            }
        }

        private void ExecuteMoveUp(object? parameter)
        {
            if (parameter is ScheduleItem item)
            {
                int index = Schedules.IndexOf(item);
                if (index > 0)
                {
                    Schedules.Move(index, index - 1);
                    SaveScheduleAsync();
                }
            }
        }

        private void ExecuteMoveDown(object? parameter)
        {
            if (parameter is ScheduleItem item)
            {
                int index = Schedules.IndexOf(item);
                if (index < Schedules.Count - 1)
                {
                    Schedules.Move(index, index + 1);
                    SaveScheduleAsync();
                }
            }
        }

        private void SetAllActive(bool active)
        {
            foreach (var item in Schedules) item.IsActive = active;
            SaveScheduleAsync();
        }

        public void HandleDroppedFiles(string[] files)
        {
            bool added = false;
            foreach (var path in files)
            {
                bool isDir = Directory.Exists(path);
                bool isFile = File.Exists(path);
                if (isDir || (isFile && _supportedExtensions.Contains(Path.GetExtension(path).ToLower())))
                {
                    var newItem = new ScheduleItem
                    {
                        FilePath = path,
                        IsFolder = isDir,
                        DayOfWeek = DateTime.Now.DayOfWeek,
                        TriggerTime = TimeSpan.Zero,
                        TargetMonitorId = AvailableMonitors.FirstOrDefault(m => !m.Primary)?.DeviceName ?? AvailableMonitors.First().DeviceName,
                        IsLooping = false
                    };
                    Schedules.Add(newItem);
                    added = true;
                }
            }
            if (added) SaveScheduleAsync();
        }

        private void InternalPlayer_EndReached(object? sender, EventArgs e)
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                _isPlayingInternally = false;
                _currentInternalFilePath = string.Empty;
                if (_activeWindows.Count == 0) StatusText = "IDLE - Ожидание расписания";
                InternalPlayer.Stop();
            });
        }

        private void SetAutoStart(bool enable)
        {
            try
            {
                string appName = "VideoScheduler";
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exePath)) return;
                using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key != null)
                    {
                        if (enable) key.SetValue(appName, $"\"{exePath}\"");
                        else key.DeleteValue(appName, false);
                    }
                }
            }
            catch { }
        }

        private async void SystemEvents_DisplaySettingsChanged(object? sender, EventArgs e)
        {
            await System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                AvailableMonitors.Clear();
                foreach (var screen in Screen.AllScreens) AvailableMonitors.Add(screen);
                var disconnectedMonitors = _activeWindows.Keys.Where(k => !AvailableMonitors.Any(m => m.DeviceName == k)).ToList();
                foreach (var missing in disconnectedMonitors)
                {
                    await _activeWindows[missing].StopWithFadeAsync();
                    _activeWindows.Remove(missing);
                }
            });
        }

        public void SeekToPosition(double percent)
        {
            float position = (float)(percent / 100.0);
            var activeWin = _activeWindows.Values.FirstOrDefault();
            if (activeWin != null) activeWin.SetPosition(position);
            else if (_isPlayingInternally && InternalPlayer != null && InternalPlayer.IsSeekable) InternalPlayer.Position = position;
        }

        private void SchedulerTimer_Tick(object? sender, EventArgs e)
        {
            try
            {
                long time = 0; long length = 0; bool isPlayingVideo = false;
                var activeWin = _activeWindows.Values.FirstOrDefault();
                if (activeWin != null) { time = activeWin.GetTime(); length = activeWin.GetLength(); isPlayingVideo = length > 0; }
                else if (_isPlayingInternally && InternalPlayer != null) { time = InternalPlayer.Time; length = InternalPlayer.Length; isPlayingVideo = length > 0; }

                if (isPlayingVideo)
                {
                    PlaybackProgress = ((double)time / length) * 100.0;
                    CurrentTimeText = TimeSpan.FromMilliseconds(time).ToString(@"hh\:mm\:ss");
                    RemainingTimeText = "-" + TimeSpan.FromMilliseconds(length - time).ToString(@"hh\:mm\:ss");
                }
                else if (activeWin != null || _isPlayingInternally)
                {
                    PlaybackProgress = 100; CurrentTimeText = "КАРТИНКА"; RemainingTimeText = "";
                }
                else
                {
                    PlaybackProgress = 0; CurrentTimeText = "00:00:00"; RemainingTimeText = "00:00:00";
                }

                var now = DateTime.Now; var currentDay = now.DayOfWeek; var currentTime = now.TimeOfDay;
                var activeItems = Schedules.Where(s => s.IsActive).ToList();

                foreach (var item in activeItems)
                {
                    if (item.DayOfWeek != currentDay) continue;

                    var timeDiff = (currentTime - item.TriggerTime).TotalMinutes;
                    bool isExactTime = Math.Abs(timeDiff) < 0.05;
                    bool isCatchUp = timeDiff > 0 && timeDiff <= 15.0 && item.LastPlayed.Date < now.Date;

                    if (isExactTime || isCatchUp)
                    {
                        if (_activeWindows.ContainsKey(item.TargetMonitorId)) continue;
                        if (_isPlayingInternally && AvailableMonitors.Count == 1) continue;
                        item.LastPlayed = now;
                        SaveScheduleAsync();
                        _internalFirstStartDone = false;
                        StartPlayback(item);
                    }
                }
            }
            catch (Exception ex)
            {
                _storageService.LogEvent($"ОШИБКА В ТАЙМЕРЕ: {ex.Message}");
            }
        }

        private void StartPlayback(ScheduleItem item)
        {
            try
            {
                if (!item.IsFileExists)
                {
                    StatusText = $"ОШИБКА: Файл {item.FileName} не найден!";
                    _storageService.LogEvent($"Попытка запустить несуществующий файл: {item.FilePath}");
                    return;
                }

                StatusText = $"ТРАНСЛЯЦИЯ (Активных экранов: {_activeWindows.Count + 1})";
                var targetScreen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == item.TargetMonitorId);

                if (_activeWindows.ContainsKey(item.TargetMonitorId))
                {
                    _activeWindows[item.TargetMonitorId].PlayNewFile(item.FilePath);
                    return;
                }

                if (targetScreen == null || targetScreen.Primary)
                {
                    if (_isPlayingInternally) InternalPlayer.Stop();

                    var media = new Media(_libVlc, item.FilePath, FromType.FromPath);
                    bool isImage = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" }.Contains(Path.GetExtension(item.FilePath).ToLower());
                    if (isImage) media.AddOption("image-duration=999999");

                    _currentInternalFilePath = item.FilePath;

                    // Запускаем. Событие InternalPlayer_Playing само установит громкость.
                    InternalPlayer.Play(media);

                    return;
                }

                int duration = AutoChangeImages ? ImageDurationSeconds : 0;
                var window = new PlaybackWindow(_libVlc, item.FilePath, targetScreen, Volume, item.IsLooping, UseFadeEffect, duration, AutoPlayNext);

                _activeWindows.Add(targetScreen.DeviceName, window);
                window.Closed += (s, e) => {
                    _activeWindows.Remove(targetScreen.DeviceName);
                    if (_activeWindows.Count == 0 && !_isPlayingInternally) StatusText = "IDLE - Ожидание расписания";
                };
                window.Show();
            }
            catch (Exception ex)
            {
                StatusText = $"ОШИБКА ЗАПУСКА. См. логи.";
                _storageService.LogEvent($"Ошибка запуска {item.FilePath}: {ex.Message}");
            }
        }

        private async Task FadeInternalVolumeAsync(int start, int end, int durationMs)
        {
            int steps = 20; int delay = durationMs / steps; double diff = end - start;
            for (int i = 1; i <= steps; i++)
            {
                if (!_isPlayingInternally) break;
                InternalPlayer.Volume = (int)(start + (diff * i / steps)); await Task.Delay(delay);
            }
        }

        private void ExecuteAddFile(object? parameter)
        {
            var ofd = new Microsoft.Win32.OpenFileDialog { Filter = "Media Files|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp" };
            if (ofd.ShowDialog() == true) AddNewItem(ofd.FileName, false);
        }

        private void ExecuteAddFolder(object? parameter)
        {
            using (var fbd = new FolderBrowserDialog()) { if (fbd.ShowDialog() == DialogResult.OK) AddNewItem(fbd.SelectedPath, true); }
        }

        private void AddNewItem(string path, bool isFolder)
        {
            var newItem = new ScheduleItem
            {
                FilePath = path,
                IsFolder = isFolder,
                DayOfWeek = DateTime.Now.DayOfWeek,
                TriggerTime = TimeSpan.Zero,
                TargetMonitorId = AvailableMonitors.FirstOrDefault(m => !m.Primary)?.DeviceName ?? AvailableMonitors.First().DeviceName,
                IsLooping = false
            };
            Schedules.Add(newItem); SaveScheduleAsync();
        }

        private async void ExecuteRemoveSchedule(object? parameter)
        {
            try
            {
                if (parameter is ScheduleItem item)
                {
                    if (_activeWindows.ContainsKey(item.TargetMonitorId))
                    {
                        await _activeWindows[item.TargetMonitorId].StopWithFadeAsync();
                        _activeWindows.Remove(item.TargetMonitorId);
                    }
                    else if (_isPlayingInternally && _currentInternalFilePath == item.FilePath)
                    {
                        InternalPlayer.Stop();
                        _isPlayingInternally = false;
                        _currentInternalFilePath = string.Empty;
                        StatusText = "IDLE - Ожидание расписания";
                    }
                    Schedules.Remove(item); SaveScheduleAsync();
                }
            }
            catch (Exception ex)
            {
                _storageService.LogEvent($"Ошибка при удалении: {ex.Message}");
            }
        }

        private async Task ExecuteKillSwitchAsync()
        {
            var tasks = _activeWindows.Values.Select(w => w.StopWithFadeAsync()).ToList();
            await Task.WhenAll(tasks); _activeWindows.Clear();
            if (_isPlayingInternally)
            {
                InternalPlayer.EndReached -= InternalPlayer_EndReached;
                if (UseFadeEffect) await FadeInternalVolumeAsync(InternalPlayer.Volume, 0, 1000);
                InternalPlayer.Stop();
                InternalPlayer.EndReached += InternalPlayer_EndReached;
                _isPlayingInternally = false; _currentInternalFilePath = string.Empty;
                _internalFirstStartDone = false;
            }
            StatusText = "ВСЕ ТРАНСЛЯЦИИ ОСТАНОВЛЕНЫ";
        }
    }
}