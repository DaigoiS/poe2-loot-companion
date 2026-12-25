using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace Poe2LootCompanion {
    public class ReleaseCheckResult {
        public bool Success { get; set; }
        public bool UpdateAvailable { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string TagName { get; set; }
        public string ReleaseName { get; set; }
        public string ReleaseNotes { get; set; }
        public string HtmlUrl { get; set; }
        public string AssetUrl { get; set; }
        public string AssetName { get; set; }
        public string Error { get; set; }
    }

    public static class AutoUpdater {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        public static string ResolveRepo(AppConfig config) {
            if (config != null && !string.IsNullOrEmpty(config.UpdateRepo)) {
                return config.UpdateRepo.Trim().Trim('/');
            }
            return (AppVersion.DefaultUpdateRepo ?? "").Trim().Trim('/');
        }

        public static ReleaseCheckResult CheckLatestRelease(string repo) {
            var res = new ReleaseCheckResult {
                CurrentVersion = AppVersion.Current
            };
            if (string.IsNullOrEmpty(repo) || !repo.Contains("/")) {
                res.Error = UiText.T("GitHub repository not configured (updateRepo in config.json).", "Не указан GitHub-репозиторий (updateRepo в config.json).");
                return res;
            }

            try {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
                string apiUrl = "https://api.github.com/repos/" + repo + "/releases/latest";
                var req = (HttpWebRequest)WebRequest.Create(apiUrl);
                req.Method = "GET";
                req.UserAgent = "PoE2-Loot-Companion/" + AppVersion.Current;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 10000;

                string raw;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    raw = sr.ReadToEnd();
                }

                var obj = Json.DeserializeObject(raw) as Dictionary<string, object>;
                if (obj == null || !obj.ContainsKey("tag_name")) {
                    res.Error = UiText.T("Invalid response from GitHub Releases API.", "Некорректный ответ GitHub Releases API.");
                    return res;
                }

                string tag = Convert.ToString(obj["tag_name"]) ?? "";
                res.TagName = tag;
                res.LatestVersion = NormalizeVersion(tag);
                res.ReleaseName = obj.ContainsKey("name") ? Convert.ToString(obj["name"]) : tag;
                res.ReleaseNotes = obj.ContainsKey("body") ? Convert.ToString(obj["body"]) : "";
                res.HtmlUrl = obj.ContainsKey("html_url") ? Convert.ToString(obj["html_url"]) : ("https://github.com/" + repo + "/releases");

                if (obj.ContainsKey("assets")) {
                    var assets = obj["assets"] as object[];
                    if (assets != null) {
                        foreach (object aObj in assets) {
                            var a = aObj as Dictionary<string, object>;
                            if (a == null) continue;
                            string name = a.ContainsKey("name") ? Convert.ToString(a["name"]) : "";
                            string dl = a.ContainsKey("browser_download_url") ? Convert.ToString(a["browser_download_url"]) : "";
                            if (string.IsNullOrEmpty(dl)) continue;
                            if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) {
                                res.AssetName = name;
                                res.AssetUrl = dl;
                                break;
                            }
                        }
                    }
                }

                if (string.IsNullOrEmpty(res.AssetUrl)) {
                    res.Error = UiText.T("Release " + tag + " has no ZIP asset.", "В релизе " + tag + " не найден ZIP-архив обновления.");
                    return res;
                }

                res.Success = true;
                res.UpdateAvailable = CompareVersions(res.LatestVersion, AppVersion.Current) > 0;
                return res;
            } catch (WebException wex) {
                var hResp = wex.Response as HttpWebResponse;
                if (hResp != null && (int)hResp.StatusCode == 404) {
                    res.Error = UiText.T("No releases published yet in " + repo + ".", "Релизы пока не опубликованы в " + repo + ".");
                } else {
                    res.Error = UiText.T("GitHub API error: ", "Ошибка GitHub API: ") + wex.Message;
                }
                return res;
            } catch (Exception ex) {
                res.Error = UiText.T("Update check failed: ", "Ошибка проверки обновлений: ") + ex.Message;
                return res;
            }
        }

        // Downloads the latest portable ZIP, extracts it in %TEMP%, and launches a detached updater script
        // that waits for this process to close, updates binaries/data (NEVER overwriting config.json or build_profile.json!),
        // and restarts poe2-companion.exe automatically.
        public static void DownloadAndLaunchInstaller(ReleaseCheckResult release, string appBaseDir, Action<string> onProgress) {
            if (release == null || string.IsNullOrEmpty(release.AssetUrl)) {
                throw new InvalidOperationException(UiText.T("Missing release archive URL.", "Отсутствует ссылка на архив релиза."));
            }

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
            string workDir = Path.Combine(Path.GetTempPath(), "poe2-companion-update-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(workDir);
            string zipPath = Path.Combine(workDir, "release.zip");
            string extractDir = Path.Combine(workDir, "extracted");
            Directory.CreateDirectory(extractDir);

            if (onProgress != null) onProgress(UiText.T("Downloading " + release.TagName + "...", "Скачиваю " + release.TagName + "..."));
            using (var wc = new WebClient()) {
                wc.Headers.Add("User-Agent", "PoE2-Loot-Companion/" + AppVersion.Current);
                wc.DownloadFile(release.AssetUrl, zipPath);
            }

            if (onProgress != null) onProgress(UiText.T("Extracting archive...", "Распаковываю архив..."));
            var tarPsi = new ProcessStartInfo {
                FileName = "tar.exe",
                Arguments = "-xf \"" + zipPath + "\" -C \"" + extractDir + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            using (var p = Process.Start(tarPsi)) {
                string err = p.StandardError.ReadToEnd();
                p.WaitForExit(30000);
                if (p.ExitCode != 0) {
                    throw new Exception(UiText.T("Failed to extract archive: ", "Не удалось распаковать архив: ") + err);
                }
            }

            // Locate extracted root (either extracted\poe2-loot-companion\ or extracted\)
            string srcRoot = extractDir;
            string nested = Path.Combine(extractDir, "poe2-loot-companion");
            if (Directory.Exists(nested) && File.Exists(Path.Combine(nested, "bin", "poe2-companion.exe"))) {
                srcRoot = nested;
            }
            if (!File.Exists(Path.Combine(srcRoot, "bin", "poe2-companion.exe"))) {
                throw new Exception(UiText.T("bin\\poe2-companion.exe not found in downloaded archive.", "В скачанном архиве не найден bin\\poe2-companion.exe."));
            }

            if (onProgress != null) onProgress(UiText.T("Applying update and restarting...", "Применяю обновление и перезапускаю..."));
            int myPid = Process.GetCurrentProcess().Id;
            string exePath = Path.Combine(appBaseDir, "bin", "poe2-companion.exe");
            string batPath = Path.Combine(workDir, "apply_update.cmd");

            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("setlocal");
            sb.AppendLine("set \"SRC=" + srcRoot + "\"");
            sb.AppendLine("set \"DST=" + appBaseDir.TrimEnd('\\') + "\"");
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq " + myPid + "\" 2>nul | find \"" + myPid + "\" >nul");
            sb.AppendLine("if not errorlevel 1 (");
            sb.AppendLine("  ping -n 2 127.0.0.1 >nul");
            sb.AppendLine("  goto waitloop");
            sb.AppendLine(")");
            sb.AppendLine("if not exist \"%DST%\\bin\" mkdir \"%DST%\\bin\"");
            sb.AppendLine("if not exist \"%DST%\\assets\" mkdir \"%DST%\\assets\"");
            sb.AppendLine("copy /Y \"%SRC%\\bin\\poe2-companion.exe\" \"%DST%\\bin\\poe2-companion.exe\" >nul");
            sb.AppendLine("if exist \"%SRC%\\stat_matrix.json\" copy /Y \"%SRC%\\stat_matrix.json\" \"%DST%\\stat_matrix.json\" >nul");
            sb.AppendLine("if exist \"%SRC%\\assets\\app.ico\" copy /Y \"%SRC%\\assets\\app.ico\" \"%DST%\\assets\\app.ico\" >nul");
            sb.AppendLine("if exist \"%SRC%\\run.cmd\" copy /Y \"%SRC%\\run.cmd\" \"%DST%\\run.cmd\" >nul");
            sb.AppendLine("if exist \"%SRC%\\README.md\" copy /Y \"%SRC%\\README.md\" \"%DST%\\README.md\" >nul");
            sb.AppendLine("if not exist \"%DST%\\config.json\" if exist \"%SRC%\\config.json\" copy /Y \"%SRC%\\config.json\" \"%DST%\\config.json\" >nul");
            sb.AppendLine("start \"\" \"" + exePath + "\"");
            sb.AppendLine("rmdir /S /Q \"" + workDir + "\" >nul 2>&1");
            sb.AppendLine("exit /b 0");

            File.WriteAllText(batPath, sb.ToString(), new UTF8Encoding(false));

            var psi = new ProcessStartInfo {
                FileName = "cmd.exe",
                Arguments = "/c \"" + batPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            Process.Start(psi);
        }

        public static string NormalizeVersion(string raw) {
            if (string.IsNullOrEmpty(raw)) return "0.0.0";
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash > 0) s = s.Substring(0, dash);
            return s.Trim();
        }

        public static int CompareVersions(string a, string b) {
            int[] pa = ParseVersionParts(NormalizeVersion(a));
            int[] pb = ParseVersionParts(NormalizeVersion(b));
            for (int i = 0; i < 4; i++) {
                if (pa[i] != pb[i]) return pa[i].CompareTo(pb[i]);
            }
            return 0;
        }

        private static int[] ParseVersionParts(string v) {
            int[] res = new int[4];
            if (string.IsNullOrEmpty(v)) return res;
            string[] parts = v.Split('.');
            for (int i = 0; i < parts.Length && i < 4; i++) {
                int n;
                if (int.TryParse(parts[i], out n)) res[i] = n;
            }
            return res;
        }
    }
}
