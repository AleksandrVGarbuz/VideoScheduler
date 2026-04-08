using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using VideoScheduler.Models;

namespace VideoScheduler.Services
{
    public class StorageService
    {
        private readonly string _scheduleFile = "schedule.json";
        private readonly string _configFile = "config.json";
        private readonly string _logFile = "logs.txt";
        private readonly string _oldLogFile = "logs_old.txt";
        private readonly long _maxLogSize = 5 * 1024 * 1024; // 5 Мегабайт

        public void LogEvent(string message)
        {
            try
            {
                FileInfo fileInfo = new FileInfo(_logFile);

                // ПУНКТ 2: Ротация логов. Если файл больше 5МБ, переименовываем его.
                if (fileInfo.Exists && fileInfo.Length > _maxLogSize)
                {
                    if (File.Exists(_oldLogFile)) File.Delete(_oldLogFile);
                    File.Move(_logFile, _oldLogFile);
                }

                string logEntry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n";
                File.AppendAllText(_logFile, logEntry);
            }
            catch { /* Игнорируем ошибки записи логов */ }
        }

        public List<ScheduleItem> LoadSchedule()
        {
            if (!File.Exists(_scheduleFile)) return new List<ScheduleItem>();
            try
            {
                var json = File.ReadAllText(_scheduleFile);
                return JsonConvert.DeserializeObject<List<ScheduleItem>>(json) ?? new List<ScheduleItem>();
            }
            catch { return new List<ScheduleItem>(); }
        }

        public void SaveSchedule(IEnumerable<ScheduleItem> schedule)
        {
            try
            {
                var json = JsonConvert.SerializeObject(schedule, Formatting.Indented);
                File.WriteAllText(_scheduleFile, json);
            }
            catch { }
        }

        public SystemConfiguration LoadConfig()
        {
            if (!File.Exists(_configFile)) return new SystemConfiguration();
            try
            {
                var json = File.ReadAllText(_configFile);
                return JsonConvert.DeserializeObject<SystemConfiguration>(json) ?? new SystemConfiguration();
            }
            catch { return new SystemConfiguration(); }
        }

        public void SaveConfig(SystemConfiguration config)
        {
            try
            {
                var json = JsonConvert.SerializeObject(config, Formatting.Indented);
                File.WriteAllText(_configFile, json);
            }
            catch { }
        }
    }
}