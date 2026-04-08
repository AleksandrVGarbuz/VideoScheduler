using System;
using VideoScheduler.Mvvm;

namespace VideoScheduler.Models
{
    public class ScheduleItem : ObservableObject
    {
        private bool _isActive = true;
        public bool IsActive { get => _isActive; set { _isActive = value; OnPropertyChanged(); } }

        private DayOfWeek _dayOfWeek;
        public DayOfWeek DayOfWeek { get => _dayOfWeek; set { _dayOfWeek = value; OnPropertyChanged(); } }

        private TimeSpan _triggerTime;
        public TimeSpan TriggerTime { get => _triggerTime; set { _triggerTime = value; OnPropertyChanged(); } }

        private string _targetMonitorId = string.Empty;
        public string TargetMonitorId { get => _targetMonitorId; set { _targetMonitorId = value; OnPropertyChanged(); } }

        private bool _isLooping;
        public bool IsLooping { get => _isLooping; set { _isLooping = value; OnPropertyChanged(); } }

        private string _filePath = string.Empty;
        public string FilePath
        {
            get => _filePath;
            set
            {
                _filePath = value;
                OnPropertyChanged();
                FileName = System.IO.Path.GetFileName(value);
            }
        }

        private string _fileName = string.Empty;
        public string FileName { get => _fileName; set { _fileName = value; OnPropertyChanged(); } }

        private bool _isFolder;
        public bool IsFolder { get => _isFolder; set { _isFolder = value; OnPropertyChanged(); } }

        private DateTime _lastPlayed;
        public DateTime LastPlayed { get => _lastPlayed; set { _lastPlayed = value; OnPropertyChanged(); } }

        // ИНДИКАТОР ЖИВОГО ФАЙЛА (для подстветки красным)
        private bool _isFileExists = true;
        public bool IsFileExists { get => _isFileExists; set { _isFileExists = value; OnPropertyChanged(); } }
    }
}