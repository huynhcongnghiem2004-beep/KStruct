using System;
using System.IO;
using KL.SlabRebar.Application.Ports;

namespace KL.SlabRebar.Application.Services
{
    public sealed class PluginConfig
    {
        public string Language { get; set; } = "vi";
        public double DefaultCoverTopMm { get; set; } = 25.0;
        public double DefaultCoverBottomMm { get; set; } = 25.0;
        public double DefaultCoverSideMm { get; set; } = 25.0;
        public double DefaultRoundingStepMm { get; set; } = 50.0;
        public double SteelDensityKgPerM3 { get; set; } = 7850.0;
        public string LogDirectory { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KL.SlabRebar", "logs");
        public string PresetDirectory { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KL.SlabRebar", "presets");
    }

    public sealed class FilePluginLogger : IPluginLogger
    {
        private readonly string _logPath;
        private readonly object _sync = new object();

        public FilePluginLogger(string logDirectory = null)
        {
            string dir = string.IsNullOrWhiteSpace(logDirectory)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KL.SlabRebar", "logs")
                : logDirectory;
            Directory.CreateDirectory(dir);
            _logPath = Path.Combine(dir, $"kl-slabrebar-{DateTime.UtcNow:yyyyMMdd}.log");
        }

        public void Info(string message) => Write("INFO", message);
        public void Warn(string message) => Write("WARN", message);
        public void Error(string message, Exception ex = null) =>
            Write("ERROR", ex == null ? message : $"{message} | {ex.GetType().Name}: {ex.Message}");

        private void Write(string level, string message)
        {
            try
            {
                lock (_sync)
                {
                    File.AppendAllText(_logPath, $"{DateTime.UtcNow:O} [{level}] {message}{Environment.NewLine}");
                }
            }
            catch
            {
                // Avoid crashing host app on log IO failure.
            }
        }
    }
}
