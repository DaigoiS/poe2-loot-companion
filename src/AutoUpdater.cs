using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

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
        public bool IsDirectExe { get; set; }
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

                // Prefer direct standalone .exe asset; fall back to .zip archive for backwards compatibility
                string exeUrl = null, exeName = null;
                string zipUrl = null, zipName = null;
                if (obj.ContainsKey("assets")) {
                    var assets = obj["assets"] as object[];
                    if (assets != null) {
                        foreach (object aObj in assets) {
                            var a = aObj as Dictionary<string, object>;
                            if (a == null) continue;
                            string name = a.ContainsKey("name") ? Convert.ToString(a["name"]) : "";
                            string dl = a.ContainsKey("browser_download_url") ? Convert.ToString(a["browser_download_url"]) : "";
                            if (string.IsNullOrEmpty(dl)) continue;
                            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && exeUrl == null) {
                                exeName = name;
                                exeUrl = dl;
                            } else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && zipUrl == null) {
                                zipName = name;
                                zipUrl = dl;
                            }
                        }
                    }
                }

                if (!string.IsNullOrEmpty(exeUrl)) {
                    res.AssetName = exeName;
                    res.AssetUrl = exeUrl;
                    res.IsDirectExe = true;
                } else if (!string.IsNullOrEmpty(zipUrl)) {
                    res.AssetName = zipName;
                    res.AssetUrl = zipUrl;
                    res.IsDirectExe = false;
                } else {
                    res.Error = UiText.T("Release " + tag + " has no .exe or .zip asset.", "В релизе " + tag + " не найден .exe или .zip файл.");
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

        // Pure .exe self-updater (ZERO cmd.exe, ZERO .bat/.cmd files, ZERO tar.exe):
        // Downloads the new poe2-companion.exe into %TEMP% and launches it with --apply-update.
        public static void DownloadAndLaunchInstaller(ReleaseCheckResult release, string appBaseDir, Action<string> onProgress) {
            if (release == null || string.IsNullOrEmpty(release.AssetUrl)) {
                throw new InvalidOperationException(UiText.T("Missing release download URL.", "Отсутствует ссылка на загрузку релиза."));
            }

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
            string workDir = Path.Combine(Path.GetTempPath(), "poe2-companion-update-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(workDir);
            string stagedExe = null;

            if (onProgress != null) onProgress(UiText.T("Downloading " + release.TagName + "...", "Скачиваю " + release.TagName + "..."));
            if (release.IsDirectExe) {
                stagedExe = Path.Combine(workDir, "poe2-companion.exe");
                using (var wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "PoE2-Loot-Companion/" + AppVersion.Current);
                    wc.DownloadFile(release.AssetUrl, stagedExe);
                }
            } else {
                string zipPath = Path.Combine(workDir, "release.zip");
                string extractDir = Path.Combine(workDir, "extracted");
                using (var wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "PoE2-Loot-Companion/" + AppVersion.Current);
                    wc.DownloadFile(release.AssetUrl, zipPath);
                }
                if (onProgress != null) onProgress(UiText.T("Extracting archive...", "Распаковываю архив..."));
                ZipFile.ExtractToDirectory(zipPath, extractDir);

                string[] candidates = new string[] {
                    Path.Combine(extractDir, "poe2-companion.exe"),
                    Path.Combine(extractDir, "poe2-loot-companion", "poe2-companion.exe"),
                    Path.Combine(extractDir, "poe2-loot-companion", "bin", "poe2-companion.exe"),
                    Path.Combine(extractDir, "bin", "poe2-companion.exe")
                };
                foreach (string c in candidates) {
                    if (File.Exists(c)) { stagedExe = c; break; }
                }
            }

            if (string.IsNullOrEmpty(stagedExe) || !File.Exists(stagedExe)) {
                throw new Exception(UiText.T("poe2-companion.exe not found in downloaded release.", "В скачанном релизе не найден poe2-companion.exe."));
            }

            if (onProgress != null) onProgress(UiText.T("Applying update and restarting...", "Применяю обновление и перезапускаю..."));
            int myPid = Process.GetCurrentProcess().Id;
            string currentExe = Application.ExecutablePath;

            var psi = new ProcessStartInfo {
                FileName = stagedExe,
                Arguments = string.Format("--apply-update {0} \"{1}\" \"{2}\"", myPid, currentExe, workDir),
                UseShellExecute = false,
                CreateNoWindow = true
            };
            Process.Start(psi);
        }

        // Executed by the temporary downloaded .exe: waits for the old process to exit,
        // replaces the target .exe (and external stat_matrix.json if present, preserving config.json & build_profile.json),
        // then starts the updated .exe with --cleanup-update.
        public static int RunApplyUpdateMode(string[] args) {
            if (args == null || args.Length < 4) return 1;
            int oldPid;
            if (!int.TryParse(args[1], out oldPid)) oldPid = 0;
            string targetExe = args[2];
            string workDir = args[3];

            if (oldPid > 0) {
                try {
                    using (var oldProc = Process.GetProcessById(oldPid)) {
                        oldProc.WaitForExit(15000);
                    }
                } catch { }
            }

            string selfExe = Application.ExecutablePath;
            string targetDir = Path.GetDirectoryName(targetExe);
            if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir)) {
                Directory.CreateDirectory(targetDir);
            }

            bool copied = false;
            Exception lastErr = null;
            for (int attempt = 0; attempt < 25; attempt++) {
                try {
                    File.Copy(selfExe, targetExe, true);
                    copied = true;
                    break;
                } catch (Exception ex) {
                    lastErr = ex;
                    Thread.Sleep(250);
                }
            }

            if (!copied) {
                MessageBox.Show(
                    "Failed to replace " + targetExe + ":\n" + (lastErr != null ? lastErr.Message : "Access denied"),
                    "PoE2 Loot Companion Update",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }

            // If user keeps an external stat_matrix.json alongside the .exe, refresh it from the updated embedded resource
            try {
                string extMatrix = Path.Combine(targetDir, "stat_matrix.json");
                string embeddedMatrix = StatMatrix.ReadEmbeddedResource("stat_matrix.json");
                if (File.Exists(extMatrix) && !string.IsNullOrEmpty(embeddedMatrix)) {
                    File.WriteAllText(extMatrix, embeddedMatrix, new UTF8Encoding(false));
                }
            } catch { }

            try {
                Process.Start(new ProcessStartInfo {
                    FileName = targetExe,
                    Arguments = "--cleanup-update \"" + workDir + "\"",
                    UseShellExecute = false
                });
            } catch { }
            return 0;
        }

        public static void CleanupUpdateDirAsync(string workDir) {
            if (string.IsNullOrEmpty(workDir)) return;
            System.Threading.Tasks.Task.Run(() => {
                for (int i = 0; i < 15; i++) {
                    try {
                        if (Directory.Exists(workDir)) {
                            Directory.Delete(workDir, true);
                        }
                        return;
                    } catch {
                        Thread.Sleep(400);
                    }
                }
            });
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
