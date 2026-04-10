using LibVLCSharp.Shared;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using System.Windows.Media;

using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace VideoScheduler.Views
{
    public partial class PlaybackWindow : Window
    {
        private LibVLC _libVLC;

        // ИСПРАВЛЕНИЕ: Двухплеерная модель (Dual-Player)
        private MediaPlayer _playerA = null!;
        private MediaPlayer _playerB = null!;
        private bool _isPlayerAActive = true;
        private bool _isFirstStartDone = false;

        public string TargetMonitorName { get; }
        private int _targetVolume;
        private bool _useFade;
        private bool _isLooping;
        private int _imageDurationSeconds;
        private bool _autoPlayNext;

        private List<string> _playlist = new List<string>();
        private int _currentIndex = 0;
        private DispatcherTimer _imageTimer;

        public string CurrentFilePath { get; private set; } = string.Empty;

        private readonly string[] _videoExtensions = { ".mp4", ".mkv", ".avi", ".mov", ".wmv" };
        private readonly string[] _imageExtensions = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" };

        private Screen _targetScreen = null!;

        // Удобные ссылки на активный и фоновый плееры
        private MediaPlayer ActivePlayer => _isPlayerAActive ? _playerA : _playerB;
        private MediaPlayer BackgroundPlayer => _isPlayerAActive ? _playerB : _playerA;
        private LibVLCSharp.WPF.VideoView ActiveView => _isPlayerAActive ? VlcVideoViewA : VlcVideoViewB;
        private LibVLCSharp.WPF.VideoView BackgroundView => _isPlayerAActive ? VlcVideoViewB : VlcVideoViewA;

        public PlaybackWindow(LibVLC libVLC, string path, Screen targetScreen, int targetVolume, bool isLooping, bool useFade, int imageDurationSeconds, bool autoPlayNext)
        {
            InitializeComponent();

            _libVLC = libVLC;
            TargetMonitorName = targetScreen.DeviceName;
            _targetVolume = targetVolume;
            _useFade = useFade;
            _isLooping = isLooping;
            _imageDurationSeconds = imageDurationSeconds;
            _autoPlayNext = autoPlayNext;
            _targetScreen = targetScreen;

            this.WindowStartupLocation = WindowStartupLocation.Manual;
            this.ShowInTaskbar = false;
            this.Background = new SolidColorBrush(Colors.Black);

            _imageTimer = new DispatcherTimer();
            _imageTimer.Tick += ImageTimer_Tick;

            UpdatePlaylist(path);

            this.Loaded += PlaybackWindow_Loaded;
        }

        public void UpdatePlaylist(string path)
        {
            _playlist.Clear();
            _currentIndex = 0;

            if (Directory.Exists(path))
            {
                _playlist = Directory.GetFiles(path)
                                     .Where(f => _videoExtensions.Contains(Path.GetExtension(f).ToLower()) ||
                                                 _imageExtensions.Contains(Path.GetExtension(f).ToLower()))
                                     .OrderBy(f => f)
                                     .ToList();
            }
            else if (File.Exists(path))
            {
                _playlist.Add(path);
            }
        }

        public void PlayNewFile(string path)
        {
            _imageTimer.Stop();
            UpdatePlaylist(path);
            if (_playlist.Any()) _ = PlayCurrentIndexAsync();
        }

        private void PlaybackWindow_Loaded(object sender, RoutedEventArgs e)
        {
            var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice;
            double dpiX = transform == null ? 1.0 : transform.Value.M11;
            double dpiY = transform == null ? 1.0 : transform.Value.M22;

            this.WindowState = WindowState.Normal;
            this.Left = (_targetScreen.Bounds.X / dpiX) - 1;
            this.Top = (_targetScreen.Bounds.Y / dpiY) - 1;
            this.Width = (_targetScreen.Bounds.Width / dpiX) + 2;
            this.Height = (_targetScreen.Bounds.Height / dpiY) + 2;

            // Инициализируем оба плеера
            _playerA = new MediaPlayer(_libVLC);
            _playerB = new MediaPlayer(_libVLC);

            VlcVideoViewA.MediaPlayer = _playerA;
            VlcVideoViewB.MediaPlayer = _playerB;

            _playerA.EndReached += MediaPlayer_EndReached;
            _playerB.EndReached += MediaPlayer_EndReached;
            _playerA.EncounteredError += MediaPlayer_EncounteredError;
            _playerB.EncounteredError += MediaPlayer_EncounteredError;

            // Подписка остается, но сам метод теперь пустой (чтобы не перебивать звук)
            _playerA.Playing += MediaPlayer_Playing;
            _playerB.Playing += MediaPlayer_Playing;

            if (_playlist.Any()) _ = PlayCurrentIndexAsync();
            else this.Close();
        }

        // Событие точной готовности аудио/видео
        private void MediaPlayer_Playing(object? sender, EventArgs e)
        {
            // Оставляем пустым. 
            // Управление звуком перенесено в PlayCurrentIndexAsync для корректной работы с AVI.
        }

        private void MediaPlayer_EncounteredError(object? sender, EventArgs e)
        {
            System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() => GoToNext()));
        }

        // БЕСШОВНАЯ СКЛЕЙКА (Gapless Playback)
        private async Task PlayCurrentIndexAsync()
        {
            _imageTimer.Stop();
            if (_currentIndex >= _playlist.Count) return;

            string currentFile = _playlist[_currentIndex];
            CurrentFilePath = currentFile;
            bool isImage = _imageExtensions.Contains(Path.GetExtension(currentFile).ToLower());

            var media = new Media(_libVLC, currentFile, FromType.FromPath);
            if (isImage) media.AddOption("image-duration=999999");
            if (_isLooping && _playlist.Count == 1 && !isImage) media.AddOption("input-repeat=65535");

            // 1. СНАЧАЛА ГЛУШИМ фоновый плеер, чтобы звук не накладывался при загрузке
            BackgroundPlayer.Volume = 0;
            BackgroundPlayer.Play(media);

            // 2. Ждем 300мс. Для AVI это критически важно — даем время аудиодорожке прогрузиться!
            await Task.Delay(300);

            // 3. Выводим готовый фон на передний план, а старый прячем (без моргания!)
            BackgroundView.Visibility = Visibility.Visible;
            ActiveView.Visibility = Visibility.Hidden;

            // 4. Останавливаем старый плеер
            if (_isFirstStartDone)
            {
                ActivePlayer.Stop();
            }

            // 5. Меняем их роли (фоновый стал активным)
            _isPlayerAActive = !_isPlayerAActive;
            _isFirstStartDone = true;

            // ==========================================
            // ОРИГИНАЛЬНЫЕ ПРОПОРЦИИ И ЧЕРНЫЕ ПОЛЯ
            // ==========================================
            // Устанавливая null, мы говорим плееру: "Впиши картинку целиком без искажений".
            // Пустое пространство по краям (Letterbox) будет прозрачным для плеера, 
            // и через него будет виден черный фон вашего окна (Background="Black").
            ActivePlayer.AspectRatio = null;
            ActivePlayer.CropGeometry = null;

            // ==========================================
            // БЕЗОПАСНАЯ ПОДАЧА ЗВУКА
            // ==========================================
            // Теперь аудиодорожка точно существует, можем безопасно менять громкость
            if (!isImage)
            {
                if (_useFade)
                {
                    ActivePlayer.Volume = 0; // Начинаем с нуля
                    _ = FadeVolumeAsync(ActivePlayer, 0, _targetVolume, 1500);
                }
                else
                {
                    ActivePlayer.Volume = _targetVolume;
                }
            }
            else
            {
                // На всякий случай жестко глушим картинки
                ActivePlayer.Volume = 0;
            }

            if (isImage && _playlist.Count > 1 && _imageDurationSeconds > 0 && _autoPlayNext)
            {
                _imageTimer.Interval = TimeSpan.FromSeconds(_imageDurationSeconds);
                _imageTimer.Start();
            }
        }

        private void ImageTimer_Tick(object? sender, EventArgs e)
        {
            _imageTimer.Stop();
            GoToNext();
        }

        private void MediaPlayer_EndReached(object? sender, EventArgs e)
        {
            // Проверяем, что событие пришло от активного плеера, а не от остановленного
            if (sender != ActivePlayer) return;

            System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_autoPlayNext) GoToNext();
                else { ActivePlayer.Stop(); this.Close(); }
            }));
        }

        private void GoToNext()
        {
            _currentIndex++;
            if (_currentIndex >= _playlist.Count)
            {
                if (_isLooping && _playlist.Count > 0)
                {
                    _currentIndex = 0;
                    _ = PlayCurrentIndexAsync();
                }
                else
                {
                    ActivePlayer.Stop();
                    this.Close();
                }
            }
            else
            {
                _ = PlayCurrentIndexAsync();
            }
        }

        public void TogglePause()
        {
            if (ActivePlayer.IsPlaying)
            {
                ActivePlayer.Pause();
                if (_imageTimer.IsEnabled) _imageTimer.Stop();
            }
            else
            {
                ActivePlayer.Play();
                if (_imageDurationSeconds > 0 && _playlist.Count > 1 && _autoPlayNext &&
                    _imageExtensions.Contains(Path.GetExtension(_playlist[_currentIndex]).ToLower()))
                {
                    _imageTimer.Start();
                }
            }
        }

        public async Task StopWithFadeAsync()
        {
            _imageTimer?.Stop();
            ActivePlayer.EndReached -= MediaPlayer_EndReached;
            if (_useFade) await FadeVolumeAsync(ActivePlayer.Volume, 0, 1000);
            ActivePlayer.Stop();
            this.Close();
        }

        public void SetPosition(float position)
        {
            if (ActivePlayer.IsSeekable) ActivePlayer.Position = position;
        }

        private async Task FadeVolumeAsync(MediaPlayer player, int startVol, int endVol, int durationMs)
        {
            int steps = 20; int delay = durationMs / steps; double diff = endVol - startVol;
            for (int i = 1; i <= steps; i++)
            {
                if (player == null || !player.IsPlaying) break;
                player.Volume = (int)(startVol + (diff * i / steps));
                await Task.Delay(delay);
            }
        }

        // Перегрузка для старого метода
        private async Task FadeVolumeAsync(int startVol, int endVol, int durationMs)
        {
            await FadeVolumeAsync(ActivePlayer, startVol, endVol, durationMs);
        }

        public void SetVolume(int volume)
        {
            _targetVolume = volume;
            ActivePlayer.Volume = volume;
        }

        public long GetTime() => _imageTimer.IsEnabled ? 0 : (ActivePlayer.Time);
        public long GetLength() => _imageTimer.IsEnabled ? 0 : (ActivePlayer.Length);

        protected override void OnClosed(EventArgs e)
        {
            _imageTimer?.Stop();
            if (_playerA != null) { _playerA.Dispose(); }
            if (_playerB != null) { _playerB.Dispose(); }
            base.OnClosed(e);
        }
    }
}