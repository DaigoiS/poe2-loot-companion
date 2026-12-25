using System;
using System.IO;
using System.Text;

namespace Poe2LootCompanion {
    public static class Logger {
        private static readonly object _sync = new object();
        private static string _logFilePath;
        private static bool _enabled = true;
        private static bool _consoleEcho = false;

        public static string LogFilePath {
            get { return _logFilePath; }
        }

        public static void Init(string baseDir, bool enabled, bool consoleEcho) {
            _enabled = enabled;
            _consoleEcho = consoleEcho;
            if (!enabled) return;

            string logDir = Path.Combine(baseDir, "logs");
            if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
            _logFilePath = Path.Combine(logDir, "companion_" + DateTime.Now.ToString("yyyy-MM-dd") + ".log");

            Info("============================================================");
            Info("PoE2 Loot Companion started | Log: " + _logFilePath);
        }

        public static void Info(string msg) { Write("INFO", msg); }
        public static void Debug(string msg) { Write("DEBUG", msg); }
        public static void Warn(string msg) { Write("WARN", msg); }
        public static void Error(string msg) { Write("ERROR", msg); }

        private static void Write(string level, string msg) {
            if (!_enabled && !_consoleEcho) return;
            string line = string.Format("[{0}] [{1}] {2}", DateTime.Now.ToString("HH:mm:ss.fff"), level, msg);
            lock (_sync) {
                if (_consoleEcho) {
                    Console.WriteLine(line);
                }
                if (_enabled && !string.IsNullOrEmpty(_logFilePath)) {
                    try {
                        File.AppendAllText(_logFilePath, line + Environment.NewLine, Encoding.UTF8);
                    } catch { }
                }
            }
        }
    }
}
