namespace VideoScheduler.Models
{
    public class SystemConfiguration
    {
        public int Volume { get; set; } = 50;
        public bool RunAtStartup { get; set; } = false;
        public bool UseFadeEffect { get; set; } = true;
        public int ImageDurationSeconds { get; set; } = 10;
        public bool AutoChangeImages { get; set; } = true;
        // НОВОЕ: Автоматический переход к следующему файлу в папке
        public bool AutoPlayNext { get; set; } = true;
    }
}