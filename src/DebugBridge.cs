using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Poe2LootCompanion {
    public class TooltipCandidateTrace {
        public string RegionName { get; set; }
        public Rectangle Rect { get; set; }
        public bool Accepted { get; set; }
        public string RejectReason { get; set; }
        public double Score { get; set; }
        public double DarkRatio { get; set; }
        public double TextRatio { get; set; }
        public double CenterTextRatio { get; set; }
        public double TextRowFrac { get; set; }
        public double CenterRowFrac { get; set; }
        public int ColsWithText { get; set; }
        public double Dist { get; set; }
    }

    public class TooltipRegionTrace {
        public string Name { get; set; }
        public Rectangle Bounds { get; set; }
        public int EvaluatedCount { get; set; }
        public int AcceptedCount { get; set; }
        public Rectangle BestRect { get; set; }
        public double BestScore { get; set; }
    }

    public class OcrDebugTrace : IDisposable {
        public List<TooltipRegionTrace> Regions { get; set; }
        public List<TooltipCandidateTrace> Candidates { get; set; }
        public Bitmap CropClone { get; set; }
        public Bitmap EnhancedClone { get; set; }

        public OcrDebugTrace() {
            Regions = new List<TooltipRegionTrace>();
            Candidates = new List<TooltipCandidateTrace>();
        }

        public void Dispose() {
            if (CropClone != null) { try { CropClone.Dispose(); } catch { } CropClone = null; }
            if (EnhancedClone != null) { try { EnhancedClone.Dispose(); } catch { } EnhancedClone = null; }
        }
    }

    public class GreenHoverDebugTrace {
        public string GridName { get; set; }
        public Point Cursor { get; set; }
        public Rectangle CursorMask { get; set; }
        public int CurCol { get; set; }
        public int CurRow { get; set; }
        public bool? DetectedIsQuad { get; set; }
        public bool InferredIsQuad { get; set; }
        public bool Found { get; set; }
        public int SeedCol { get; set; }
        public int SeedRow { get; set; }
        public int OutCol { get; set; }
        public int OutRow { get; set; }
        public int OutSpanW { get; set; }
        public int OutSpanH { get; set; }
        public Rectangle OutItemRect { get; set; }
        public List<string> HeatmapRows { get; set; }

        public GreenHoverDebugTrace() {
            HeatmapRows = new List<string>();
        }
    }

    public class DebugCaptureRecord {
        public int Id { get; set; }
        public string Timestamp { get; set; }
        public string Source { get; set; }       // GFN_OCR | CLIPBOARD | REPLAY
        public string Status { get; set; }       // OK | NO_TOOLTIP | REJECTED_NON_ITEM | ERROR
        public string Message { get; set; }
        public int ScreenW { get; set; }
        public int ScreenH { get; set; }
        public int CursorX { get; set; }
        public int CursorY { get; set; }
        public bool IsLeftPanel { get; set; }
        public string GridName { get; set; }
        public bool UseQuadStash { get; set; }
        public bool GreenDetected { get; set; }
        public int Col { get; set; }
        public int Row { get; set; }
        public int SpanW { get; set; }
        public int SpanH { get; set; }
        public string ItemRect { get; set; }
        public string CellRect { get; set; }
        public string TooltipBox { get; set; }
        public string DetectedRarity { get; set; }
        public bool FlavorTrimmed { get; set; }
        public int TrimmedPixelsY { get; set; }
        public List<Dictionary<string, object>> OcrLines { get; set; }
        public Dictionary<string, object> Parsed { get; set; }
        public Dictionary<string, object> Evaluation { get; set; }
        public Dictionary<string, object> Timings { get; set; }
        public Dictionary<string, object> GreenDebug { get; set; }
        public List<Dictionary<string, object>> TooltipRegions { get; set; }
        public List<Dictionary<string, object>> TooltipCandidates { get; set; }
        public Dictionary<string, string> Artifacts { get; set; }

        public DebugCaptureRecord() {
            OcrLines = new List<Dictionary<string, object>>();
            TooltipRegions = new List<Dictionary<string, object>>();
            TooltipCandidates = new List<Dictionary<string, object>>();
            Artifacts = new Dictionary<string, string>();
        }

        public Dictionary<string, object> ToSummaryDict() {
            var d = new Dictionary<string, object>();
            d["id"] = Id;
            d["timestamp"] = Timestamp;
            d["source"] = Source;
            d["status"] = Status;
            d["message"] = Message;
            d["cursor"] = new Dictionary<string, object> { { "x", CursorX }, { "y", CursorY } };
            d["grid"] = string.Format("{0}({1},{2} {3}x{4}) green={5}", GridName, Col, Row, SpanW, SpanH, GreenDetected);
            d["tooltipBox"] = TooltipBox;
            if (Parsed != null) {
                d["title"] = Parsed.ContainsKey("title") ? Parsed["title"] : null;
                d["category"] = Parsed.ContainsKey("category") ? Parsed["category"] : null;
                d["rarity"] = Parsed.ContainsKey("rarity") ? Parsed["rarity"] : null;
            }
            if (Evaluation != null) {
                d["verdict"] = Evaluation.ContainsKey("verdict") ? Evaluation["verdict"] : null;
                d["grade"] = Evaluation.ContainsKey("grade") ? Evaluation["grade"] : null;
                d["score"] = Evaluation.ContainsKey("totalScore") ? Evaluation["totalScore"] : null;
                d["reason"] = Evaluation.ContainsKey("reason") ? Evaluation["reason"] : null;
            }
            if (Timings != null && Timings.ContainsKey("totalMs")) {
                d["totalMs"] = Timings["totalMs"];
            }
            d["artifacts"] = Artifacts;
            return d;
        }
    }

    public interface IDebugHost {
        Dictionary<string, object> GetLiveStateSnapshot();
        DebugCaptureRecord TriggerLiveCaptureNow(bool holdAlt);
        DebugCaptureRecord ReplayFromFile(string imagePath, int cursorX, int cursorY, bool? forceLeftPanel);
        Dictionary<string, object> EvaluateTextOrClipboard(string clipboardText, List<string> ocrLines, string headerRarity);
        Dictionary<string, object> ReloadConfigAndMatrix();
        void ClearHighlightsRemote();
    }

    // Lightweight loopback-only real-time HTTP Debug Bridge (127.0.0.1:47821).
    // Uses TcpListener (requires ZERO admin privileges / netsh URLACL, works in both Standard & Elevated mode!).
    public class DebugBridge : IDisposable {
        public const int DefaultPort = 47821;
        private const int MaxStoredCaptures = 20;

        private readonly int _port;
        private readonly string _artifactDir;
        private readonly IDebugHost _host;
        private readonly DateTime _startedUtc = DateTime.UtcNow;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

        private readonly object _capLock = new object();
        private readonly List<DebugCaptureRecord> _captures = new List<DebugCaptureRecord>();
        private int _nextId = 0;

        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;

        public string ArtifactDir { get { return _artifactDir; } }
        public int Port { get { return _port; } }
        public bool IsListening { get { return _running; } }

        public DebugBridge(string baseDir, IDebugHost host, int port = DefaultPort) {
            _port = port;
            _host = host;
            _artifactDir = Path.Combine(baseDir, "logs", "live_debug");
            try { Directory.CreateDirectory(_artifactDir); } catch { }
        }

        public void Start() {
            try {
                _listener = new TcpListener(IPAddress.Loopback, _port);
                _listener.Start();
                _running = true;
                _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "Poe2DebugBridge" };
                _acceptThread.Start();
                Logger.Info(string.Format("Live Debug Bridge listening on http://127.0.0.1:{0} (artifacts: {1})", _port, _artifactDir));
            } catch (Exception ex) {
                Logger.Warn(string.Format("Live Debug Bridge could not bind 127.0.0.1:{0}: {1}", _port, ex.Message));
                _running = false;
            }
        }

        public void Dispose() {
            _running = false;
            try { if (_listener != null) _listener.Stop(); } catch { }
            lock (_capLock) { Monitor.PulseAll(_capLock); }
        }

        public DebugCaptureRecord RecordCapture(
            DebugCaptureRecord rec,
            Bitmap rawFrameClone,
            OcrDebugTrace ocrTrace,
            GreenHoverDebugTrace greenTrace) {

            int id;
            lock (_capLock) {
                id = ++_nextId;
                rec.Id = id;
                if (string.IsNullOrEmpty(rec.Timestamp)) {
                    rec.Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                }
            }

            // Populate structured trace metadata synchronously (fast, pure memory)
            if (greenTrace != null) {
                rec.GreenDebug = BuildGreenDebugDict(greenTrace);
            }
            if (ocrTrace != null) {
                foreach (var r in ocrTrace.Regions) {
                    rec.TooltipRegions.Add(new Dictionary<string, object> {
                        { "name", r.Name },
                        { "bounds", FormatRect(r.Bounds) },
                        { "evaluated", r.EvaluatedCount },
                        { "accepted", r.AcceptedCount },
                        { "bestRect", FormatRect(r.BestRect) },
                        { "bestScore", Math.Round(r.BestScore, 2) }
                    });
                }
                // Keep top 15 candidates (accepted first, then highest-scoring / closest rejected)
                var sorted = new List<TooltipCandidateTrace>(ocrTrace.Candidates);
                sorted.Sort((a, b) => {
                    if (a.Accepted != b.Accepted) return a.Accepted ? -1 : 1;
                    int sc = b.Score.CompareTo(a.Score);
                    if (sc != 0) return sc;
                    return a.Dist.CompareTo(b.Dist);
                });
                int limit = Math.Min(15, sorted.Count);
                for (int i = 0; i < limit; i++) {
                    var c = sorted[i];
                    rec.TooltipCandidates.Add(new Dictionary<string, object> {
                        { "region", c.RegionName },
                        { "rect", FormatRect(c.Rect) },
                        { "accepted", c.Accepted },
                        { "rejectReason", c.RejectReason },
                        { "score", Math.Round(c.Score, 2) },
                        { "darkRatio", Math.Round(c.DarkRatio, 3) },
                        { "textRatio", Math.Round(c.TextRatio, 3) },
                        { "centerTextRatio", Math.Round(c.CenterTextRatio, 3) },
                        { "textRowFrac", Math.Round(c.TextRowFrac, 3) },
                        { "centerRowFrac", Math.Round(c.CenterRowFrac, 3) },
                        { "colsWithText", c.ColsWithText },
                        { "dist", Math.Round(c.Dist, 1) }
                    });
                }
            }

            // Save PNG visual artifacts synchronously so any immediate MCP consumer (e.g. /wait) gets ready files on disk!
            // Note: callers run RecordCapture AFTER StoreAndRedraw() so the user's overlay UI has ZERO delay!
            try {
                if (!Directory.Exists(_artifactDir)) Directory.CreateDirectory(_artifactDir);
                string prefix = Path.Combine(_artifactDir, "cap_" + id.ToString("D4"));

                if (rawFrameClone != null) {
                    string rawPath = prefix + "_raw.png";
                    rawFrameClone.Save(rawPath, ImageFormat.Png);
                    rec.Artifacts["raw"] = rawPath;

                    string annPath = prefix + "_annotated.jpg";
                    SaveAnnotatedFrame(rawFrameClone, annPath, rec, ocrTrace, greenTrace);
                    rec.Artifacts["annotated"] = annPath;
                }
                if (ocrTrace != null && ocrTrace.CropClone != null) {
                    string cropPath = prefix + "_crop.png";
                    ocrTrace.CropClone.Save(cropPath, ImageFormat.Png);
                    rec.Artifacts["crop"] = cropPath;
                }
                if (ocrTrace != null && ocrTrace.EnhancedClone != null) {
                    string enhPath = prefix + "_enhanced.png";
                    ocrTrace.EnhancedClone.Save(enhPath, ImageFormat.Png);
                    rec.Artifacts["enhanced"] = enhPath;
                }
            } catch (Exception ex) {
                Logger.Warn("DebugBridge artifact save failed: " + ex.Message);
            } finally {
                if (rawFrameClone != null) { try { rawFrameClone.Dispose(); } catch { } }
                if (ocrTrace != null) { try { ocrTrace.Dispose(); } catch { } }
            }

            // Store in ring buffer & wake any real-time /wait subscribers
            lock (_capLock) {
                _captures.Add(rec);
                while (_captures.Count > MaxStoredCaptures) {
                    var old = _captures[0];
                    _captures.RemoveAt(0);
                    DeleteArtifactsSafe(old);
                }
                Monitor.PulseAll(_capLock);
            }
            return rec;
        }

        private static void DeleteArtifactsSafe(DebugCaptureRecord rec) {
            if (rec == null || rec.Artifacts == null) return;
            foreach (var kv in rec.Artifacts) {
                try { if (!string.IsNullOrEmpty(kv.Value) && File.Exists(kv.Value)) File.Delete(kv.Value); } catch { }
            }
        }

        private static void SaveAnnotatedFrame(
            Bitmap rawFrame,
            string outPath,
            DebugCaptureRecord rec,
            OcrDebugTrace ocrTrace,
            GreenHoverDebugTrace greenTrace) {

            using (var ann = new Bitmap(rawFrame.Width, rawFrame.Height, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(ann)) {
                g.DrawImageUnscaled(rawFrame, 0, 0);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                // 1) Draw rejected tooltip candidates (dashed red/orange)
                if (ocrTrace != null) {
                    using (var penRej = new Pen(Color.FromArgb(200, 255, 80, 60), 1.5f) { DashStyle = DashStyle.Dash })
                    using (var fSmall = new Font("Consolas", 8.5f, FontStyle.Bold))
                    using (var bgRej = new SolidBrush(Color.FromArgb(190, 40, 10, 10)))
                    using (var fgRej = new SolidBrush(Color.FromArgb(255, 255, 160, 140))) {
                        int drawn = 0;
                        foreach (var c in ocrTrace.Candidates) {
                            if (c.Accepted || c.Rect.IsEmpty || drawn >= 6) continue;
                            g.DrawRectangle(penRej, c.Rect);
                            string lbl = string.Format("{0}: {1}", c.RegionName, c.RejectReason);
                            g.FillRectangle(bgRej, c.Rect.X + 2, c.Rect.Y + 2, Math.Min(c.Rect.Width - 4, lbl.Length * 7 + 8), 16);
                            g.DrawString(lbl, fSmall, fgRej, c.Rect.X + 4, c.Rect.Y + 3);
                            drawn++;
                        }
                    }
                }

                // 2) Draw detected tooltipBox (solid magenta)
                Rectangle ttRect = ParseRectStr(rec.TooltipBox);
                if (!ttRect.IsEmpty) {
                    using (var penTt = new Pen(Color.FromArgb(255, 255, 0, 220), 3f))
                    using (var fLbl = new Font("Consolas", 9.5f, FontStyle.Bold))
                    using (var bgTt = new SolidBrush(Color.FromArgb(220, 45, 0, 45)))
                    using (var fgTt = new SolidBrush(Color.FromArgb(255, 255, 180, 255))) {
                        g.DrawRectangle(penTt, ttRect);
                        string lbl = string.Format("TOOLTIP {0}x{1} | hdr={2}", ttRect.Width, ttRect.Height, rec.DetectedRarity);
                        int ly = Math.Max(2, ttRect.Y - 20);
                        g.FillRectangle(bgTt, ttRect.X, ly, lbl.Length * 8 + 12, 19);
                        g.DrawString(lbl, fLbl, fgTt, ttRect.X + 4, ly + 2);
                    }
                }

                // 3) Draw detected itemRect (bright green) or fallback cellRect (orange)
                Rectangle itemR = ParseRectStr(rec.ItemRect);
                Rectangle cellR = ParseRectStr(rec.CellRect);
                Rectangle boxToDraw = !itemR.IsEmpty ? itemR : cellR;
                if (!boxToDraw.IsEmpty) {
                    Color cBox = rec.GreenDetected ? Color.FromArgb(255, 0, 255, 110) : Color.FromArgb(255, 255, 165, 0);
                    using (var penItem = new Pen(cBox, 2.5f)) {
                        g.DrawRectangle(penItem, boxToDraw);
                    }
                }

                // 4) Draw cursor mask (dashed yellow) + exact cursor crosshair (cyan)
                if (greenTrace != null && !greenTrace.CursorMask.IsEmpty) {
                    using (var penMask = new Pen(Color.FromArgb(220, 255, 235, 0), 1.5f) { DashStyle = DashStyle.Dot }) {
                        g.DrawRectangle(penMask, greenTrace.CursorMask);
                    }
                }
                using (var penCur = new Pen(Color.FromArgb(255, 0, 240, 255), 2f)) {
                    g.DrawLine(penCur, rec.CursorX - 12, rec.CursorY, rec.CursorX + 12, rec.CursorY);
                    g.DrawLine(penCur, rec.CursorX, rec.CursorY - 12, rec.CursorX, rec.CursorY + 12);
                    g.DrawEllipse(penCur, rec.CursorX - 5, rec.CursorY - 5, 10, 10);
                }

                // 5) Draw compact diagnostic header bar at bottom-left
                string verdictStr = rec.Evaluation != null && rec.Evaluation.ContainsKey("verdict") ? Convert.ToString(rec.Evaluation["verdict"]) : rec.Status;
                string titleStr = rec.Parsed != null && rec.Parsed.ContainsKey("title") ? Convert.ToString(rec.Parsed["title"]) : "-";
                string banner = string.Format("DEBUG #{0} [{1}] {2} | cur=({3},{4}) grid={5}({6},{7} {8}x{9}) green={10} | '{11}' -> {12}",
                    rec.Id, rec.Source, rec.Status, rec.CursorX, rec.CursorY,
                    rec.GridName, rec.Col, rec.Row, rec.SpanW, rec.SpanH, rec.GreenDetected, titleStr, verdictStr);
                using (var bgBar = new SolidBrush(Color.FromArgb(225, 10, 14, 22)))
                using (var fBar = new Font("Consolas", 10f, FontStyle.Bold))
                using (var fgBar = new SolidBrush(Color.White)) {
                    g.FillRectangle(bgBar, 0, ann.Height - 28, ann.Width, 28);
                    g.DrawString(banner, fBar, fgBar, 8, ann.Height - 23);
                }

                // Save compact high-quality JPEG (~250KB vs 4MB PNG) for instant MCP image transfer!
                ImageCodecInfo jpgEncoder = null;
                foreach (var c in ImageCodecInfo.GetImageEncoders()) {
                    if (c.FormatID == ImageFormat.Jpeg.Guid) { jpgEncoder = c; break; }
                }
                if (jpgEncoder != null) {
                    using (var ep = new EncoderParameters(1)) {
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
                        ann.Save(outPath, jpgEncoder, ep);
                    }
                } else {
                    ann.Save(outPath, ImageFormat.Jpeg);
                }
            }
        }

        public static Dictionary<string, object> BuildParsedDict(ParsedItem p) {
            if (p == null) return null;
            return new Dictionary<string, object> {
                { "title", p.Title },
                { "baseType", p.BaseType },
                { "category", p.Category },
                { "rarity", p.Rarity.ToString() },
                { "itemLevel", p.ItemLevel },
                { "requiresLevel", p.RequiresLevel },
                { "quality", p.Quality },
                { "pdpsQ20", p.PhysicalDpsQ20 },
                { "totalDpsQ20", p.TotalDpsQ20 },
                { "armourQ20", p.ArmourQ20 },
                { "evasionQ20", p.EvasionQ20 },
                { "energyShieldQ20", p.EnergyShieldQ20 },
                { "slotWidth", p.SlotWidth },
                { "slotHeight", p.SlotHeight },
                { "implicitCount", p.ImplicitCount },
                { "prefixCount", p.PrefixCount },
                { "suffixCount", p.SuffixCount },
                { "gameTier1Count", p.GameTier1Count },
                { "gameTier2Count", p.GameTier2Count },
                { "avgRollPercentile", p.AvgRollPercentile },
                { "isCorrupted", p.IsCorrupted },
                { "isMirrored", p.IsMirrored },
                { "hasDesecratedMod", p.HasDesecratedMod },
                { "hasCraftedMod", p.HasCraftedMod },
                { "hasFracturedMod", p.HasFracturedMod },
                { "hasForgemarkedMod", p.HasForgemarkedMod },
                { "hasUniqueMarker", p.HasUniqueMarker },
                { "hasItemBodyIndicators", p.HasItemBodyIndicators },
                { "modLines", p.ModLines },
                { "runeLines", p.RuneLines },
                { "enchantLines", p.EnchantLines }
            };
        }

        public static Dictionary<string, object> BuildEvalDict(CellEvalResult eval) {
            if (eval == null) return null;
            var d = new Dictionary<string, object> {
                { "verdict", eval.Verdict.ToString() },
                { "reason", eval.Reason },
                { "priceBig", eval.PriceBig },
                { "priceSub", eval.PriceSub },
                { "priceHint", eval.PriceHint },
                { "junkReview", eval.JunkReview },
                { "friendlyTip", eval.FriendlyTip },
                { "usefulModCount", eval.UsefulModCount },
                { "matchedRuleName", eval.MatchedRuleName },
                { "matchedFilterCount", eval.MatchedFilterCount },
                { "totalFilterCount", eval.TotalFilterCount }
            };
            if (eval.Matrix != null) {
                var m = eval.Matrix;
                d["grade"] = m.Grade;
                d["totalScore"] = Math.Round(m.TotalScore, 1);
                d["t1Count"] = m.T1Count;
                d["t2Count"] = m.T2Count;
                d["t3Count"] = m.T3Count;
                d["hasSynergyBonus"] = m.HasSynergyBonus;
                d["hasSplitIdentity"] = m.HasSplitIdentity;
                d["pseudoTotalEleRes"] = Math.Round(m.PseudoTotalEleRes, 1);
                d["pseudoTotalChaosRes"] = Math.Round(m.PseudoTotalChaosRes, 1);
                d["pseudoTotalLife"] = Math.Round(m.PseudoTotalLife, 1);
                d["pseudoTotalAttributes"] = Math.Round(m.PseudoTotalAttributes, 1);
                d["penaltyReasons"] = m.PenaltyReasons;
                d["deadModsFound"] = m.DeadModsFound;
                var smList = new List<Dictionary<string, object>>();
                foreach (var sm in m.ScoredMods) {
                    smList.Add(new Dictionary<string, object> {
                        { "tier", sm.Tier },
                        { "name", sm.Name },
                        { "rolledValue", sm.RolledValue },
                        { "weight", sm.Weight },
                        { "archetype", sm.Archetype },
                        { "rawLine", sm.RawLine }
                    });
                }
                d["scoredMods"] = smList;
            }
            if (eval.BuildFit != null && eval.BuildFit.Enabled) {
                d["buildFit"] = new Dictionary<string, object> {
                    { "buildName", eval.BuildFit.BuildName },
                    { "grade", eval.BuildFit.Grade.ToString() },
                    { "score", eval.BuildFit.Score },
                    { "badge", eval.BuildFit.BadgeText },
                    { "summary", eval.BuildFit.SummaryRu },
                    { "matchedStats", eval.BuildFit.MatchedStats }
                };
            }
            return d;
        }

        public static Dictionary<string, object> BuildTimingsDict(OcrStageTimings t) {
            if (t == null) return null;
            return new Dictionary<string, object> {
                { "captureMs", Math.Round(t.CaptureMs, 1) },
                { "gridDetectMs", Math.Round(t.GridDetectMs, 1) },
                { "tooltipBoxMs", Math.Round(t.TooltipBoxMs, 1) },
                { "preCropMs", Math.Round(t.PreCropMs, 1) },
                { "upscaleMs", Math.Round(t.UpscaleMs, 1) },
                { "winRtOcrMs", Math.Round(t.WinRtOcrMs, 1) },
                { "colorTagMs", Math.Round(t.ColorTagMs, 1) },
                { "parseMs", Math.Round(t.ParseMs, 1) },
                { "evalMs", Math.Round(t.EvalMs, 1) },
                { "totalMs", Math.Round(t.TotalMs, 1) }
            };
        }

        public static Dictionary<string, object> BuildGreenDebugDict(GreenHoverDebugTrace g) {
            if (g == null) return null;
            return new Dictionary<string, object> {
                { "gridName", g.GridName },
                { "cursor", string.Format("{0},{1}", g.Cursor.X, g.Cursor.Y) },
                { "cursorMask", FormatRect(g.CursorMask) },
                { "curCell", string.Format("({0},{1})", g.CurCol, g.CurRow) },
                { "detectedIsQuad", g.DetectedIsQuad },
                { "inferredIsQuad", g.InferredIsQuad },
                { "found", g.Found },
                { "seedCell", string.Format("({0},{1})", g.SeedCol, g.SeedRow) },
                { "outBox", string.Format("({0},{1} {2}x{3})", g.OutCol, g.OutRow, g.OutSpanW, g.OutSpanH) },
                { "outItemRect", FormatRect(g.OutItemRect) },
                { "heatmapRows", g.HeatmapRows }
            };
        }

        public static string FormatRect(Rectangle r) {
            if (r.IsEmpty) return "";
            return string.Format("{0},{1},{2},{3}", r.X, r.Y, r.Width, r.Height);
        }

        private static Rectangle ParseRectStr(string s) {
            if (string.IsNullOrEmpty(s)) return Rectangle.Empty;
            string[] p = s.Split(',');
            if (p.Length != 4) return Rectangle.Empty;
            int x, y, w, h;
            if (int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out w) && int.TryParse(p[3], out h)) {
                return new Rectangle(x, y, w, h);
            }
            return Rectangle.Empty;
        }

        private void AcceptLoop() {
            while (_running) {
                try {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(_ => HandleClient(client));
                } catch (SocketException) {
                    if (!_running) break;
                } catch (ObjectDisposedException) {
                    break;
                } catch {
                    Thread.Sleep(50);
                }
            }
        }

        private void HandleClient(TcpClient client) {
            using (client) {
                try {
                    client.ReceiveTimeout = 35000;
                    client.SendTimeout = 15000;
                    using (NetworkStream ns = client.GetStream()) {
                        string method, rawPath, body;
                        if (!ReadHttpRequest(ns, out method, out rawPath, out body)) return;

                        string path = rawPath;
                        var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        int qIdx = rawPath.IndexOf('?');
                        if (qIdx >= 0) {
                            path = rawPath.Substring(0, qIdx);
                            string qs = rawPath.Substring(qIdx + 1);
                            foreach (string pair in qs.Split('&')) {
                                if (string.IsNullOrEmpty(pair)) continue;
                                int eq = pair.IndexOf('=');
                                if (eq > 0) {
                                    query[Uri.UnescapeDataString(pair.Substring(0, eq))] = Uri.UnescapeDataString(pair.Substring(eq + 1));
                                } else {
                                    query[Uri.UnescapeDataString(pair)] = "";
                                }
                            }
                        }

                        int statusCode = 200;
                        object payload = RouteRequest(method, path, query, body, out statusCode);
                        string jsonOut = _json.Serialize(payload);
                        WriteHttpResponse(ns, statusCode, jsonOut);
                    }
                } catch { }
            }
        }

        private object RouteRequest(string method, string path, Dictionary<string, string> query, string body, out int statusCode) {
            statusCode = 200;
            try {
                if (method == "GET" && path == "/health") {
                    int latestId, count;
                    lock (_capLock) {
                        count = _captures.Count;
                        latestId = _nextId;
                    }
                    bool isAdmin = false;
                    try {
                        using (var id = WindowsIdentity.GetCurrent()) {
                            isAdmin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
                        }
                    } catch { }
                    var state = _host != null ? _host.GetLiveStateSnapshot() : new Dictionary<string, object>();
                    state["ok"] = true;
                    state["pid"] = Process.GetCurrentProcess().Id;
                    state["isAdmin"] = isAdmin;
                    state["port"] = _port;
                    state["uptimeSec"] = Math.Round((DateTime.UtcNow - _startedUtc).TotalSeconds, 1);
                    state["captureCount"] = count;
                    state["latestCaptureId"] = latestId;
                    state["artifactDir"] = _artifactDir;
                    return state;
                }

                if (method == "GET" && path == "/state") {
                    return _host != null ? _host.GetLiveStateSnapshot() : new Dictionary<string, object> { { "ok", false } };
                }

                if (method == "GET" && path == "/captures") {
                    int limit = 15;
                    if (query.ContainsKey("limit")) int.TryParse(query["limit"], out limit);
                    if (limit <= 0) limit = 15;
                    bool onlyErrors = query.ContainsKey("onlyErrors") && query["onlyErrors"].Equals("true", StringComparison.OrdinalIgnoreCase);

                    var list = new List<Dictionary<string, object>>();
                    int latestId;
                    lock (_capLock) {
                        latestId = _nextId;
                        for (int i = _captures.Count - 1; i >= 0 && list.Count < limit; i--) {
                            var c = _captures[i];
                            if (onlyErrors && c.Status == "OK") continue;
                            list.Add(c.ToSummaryDict());
                        }
                    }
                    return new Dictionary<string, object> {
                        { "ok", true },
                        { "latestCaptureId", latestId },
                        { "captures", list }
                    };
                }

                if (method == "GET" && path.StartsWith("/captures/", StringComparison.OrdinalIgnoreCase)) {
                    string idStr = path.Substring("/captures/".Length).Trim();
                    DebugCaptureRecord found = null;
                    lock (_capLock) {
                        if (idStr.Equals("latest", StringComparison.OrdinalIgnoreCase)) {
                            if (_captures.Count > 0) found = _captures[_captures.Count - 1];
                        } else {
                            int reqId;
                            if (int.TryParse(idStr, out reqId)) {
                                foreach (var c in _captures) {
                                    if (c.Id == reqId) { found = c; break; }
                                }
                            }
                        }
                    }
                    if (found == null) {
                        statusCode = 404;
                        return new Dictionary<string, object> { { "ok", false }, { "error", "Capture not found: " + idStr } };
                    }
                    return new Dictionary<string, object> { { "ok", true }, { "capture", found } };
                }

                if (method == "GET" && path == "/wait") {
                    int afterId = -1;
                    if (query.ContainsKey("afterId")) int.TryParse(query["afterId"], out afterId);
                    int timeoutMs = 25000;
                    if (query.ContainsKey("timeoutMs")) int.TryParse(query["timeoutMs"], out timeoutMs);
                    timeoutMs = Math.Max(500, Math.Min(60000, timeoutMs));

                    DebugCaptureRecord nextCap = null;
                    DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
                    lock (_capLock) {
                        if (afterId < 0) afterId = _nextId;
                        while (_running) {
                            foreach (var c in _captures) {
                                if (c.Id > afterId) { nextCap = c; break; }
                            }
                            if (nextCap != null) break;
                            int rem = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                            if (rem <= 0) break;
                            Monitor.Wait(_capLock, Math.Min(rem, 1000));
                        }
                    }
                    if (nextCap == null) {
                        return new Dictionary<string, object> {
                            { "ok", true },
                            { "timedOut", true },
                            { "latestCaptureId", _nextId },
                            { "message", "No F2 / Alt+D / Ctrl+C trigger received within " + timeoutMs + "ms." }
                        };
                    }
                    return new Dictionary<string, object> {
                        { "ok", true },
                        { "timedOut", false },
                        { "capture", nextCap }
                    };
                }

                if (method == "POST" && path == "/capture-now") {
                    if (_host == null) { statusCode = 500; return new Dictionary<string, object> { { "ok", false }, { "error", "No host" } }; }
                    bool holdAlt = true;
                    var reqObj = ParseJsonBody(body);
                    if (reqObj != null && reqObj.ContainsKey("holdAlt")) holdAlt = Convert.ToBoolean(reqObj["holdAlt"]);
                    var cap = _host.TriggerLiveCaptureNow(holdAlt);
                    if (cap == null) {
                        statusCode = 503;
                        return new Dictionary<string, object> { { "ok", false }, { "error", "Overlay busy or hidden" } };
                    }
                    return new Dictionary<string, object> { { "ok", true }, { "capture", cap } };
                }

                if (method == "POST" && path == "/replay") {
                    if (_host == null) { statusCode = 500; return new Dictionary<string, object> { { "ok", false }, { "error", "No host" } }; }
                    var reqObj = ParseJsonBody(body);
                    if (reqObj == null) { statusCode = 400; return new Dictionary<string, object> { { "ok", false }, { "error", "Invalid JSON body" } }; }

                    string imagePath = reqObj.ContainsKey("imagePath") ? Convert.ToString(reqObj["imagePath"]) : null;
                    int cx = reqObj.ContainsKey("x") ? Convert.ToInt32(reqObj["x"]) : -1;
                    int cy = reqObj.ContainsKey("y") ? Convert.ToInt32(reqObj["y"]) : -1;
                    bool? forceLeft = reqObj.ContainsKey("isLeftPanel") && reqObj["isLeftPanel"] != null
                        ? (bool?)Convert.ToBoolean(reqObj["isLeftPanel"])
                        : null;

                    if (string.IsNullOrEmpty(imagePath) && reqObj.ContainsKey("captureId")) {
                        int cid = Convert.ToInt32(reqObj["captureId"]);
                        lock (_capLock) {
                            foreach (var c in _captures) {
                                if (c.Id == cid) {
                                    if (c.Artifacts != null && c.Artifacts.ContainsKey("raw")) imagePath = c.Artifacts["raw"];
                                    if (cx < 0) cx = c.CursorX;
                                    if (cy < 0) cy = c.CursorY;
                                    break;
                                }
                            }
                        }
                    }

                    if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath)) {
                        statusCode = 404;
                        return new Dictionary<string, object> { { "ok", false }, { "error", "Image file not found: " + (imagePath ?? "<empty>") } };
                    }

                    var cap = _host.ReplayFromFile(imagePath, cx, cy, forceLeft);
                    return new Dictionary<string, object> { { "ok", true }, { "capture", cap } };
                }

                if (method == "POST" && path == "/eval-text") {
                    if (_host == null) { statusCode = 500; return new Dictionary<string, object> { { "ok", false }, { "error", "No host" } }; }
                    var reqObj = ParseJsonBody(body);
                    if (reqObj == null) { statusCode = 400; return new Dictionary<string, object> { { "ok", false }, { "error", "Invalid JSON body" } }; }
                    string clip = reqObj.ContainsKey("clipboardText") ? Convert.ToString(reqObj["clipboardText"]) : null;
                    string hdrRarity = reqObj.ContainsKey("headerRarity") ? Convert.ToString(reqObj["headerRarity"]) : "Rare";
                    List<string> lines = null;
                    if (reqObj.ContainsKey("lines") && reqObj["lines"] is object[]) {
                        lines = new List<string>();
                        foreach (object o in (object[])reqObj["lines"]) lines.Add(Convert.ToString(o));
                    }
                    var res = _host.EvaluateTextOrClipboard(clip, lines, hdrRarity);
                    res["ok"] = true;
                    return res;
                }

                if (method == "POST" && path == "/reload") {
                    if (_host == null) { statusCode = 500; return new Dictionary<string, object> { { "ok", false }, { "error", "No host" } }; }
                    var res = _host.ReloadConfigAndMatrix();
                    res["ok"] = true;
                    return res;
                }

                if (method == "POST" && path == "/clear") {
                    if (_host != null) _host.ClearHighlightsRemote();
                    return new Dictionary<string, object> { { "ok", true } };
                }

                statusCode = 404;
                return new Dictionary<string, object> { { "ok", false }, { "error", "Unknown endpoint: " + method + " " + path } };
            } catch (Exception ex) {
                statusCode = 500;
                return new Dictionary<string, object> { { "ok", false }, { "error", ex.Message }, { "stack", ex.StackTrace } };
            }
        }

        private Dictionary<string, object> ParseJsonBody(string body) {
            if (string.IsNullOrWhiteSpace(body)) return new Dictionary<string, object>();
            return _json.Deserialize<Dictionary<string, object>>(body);
        }

        private static bool ReadHttpRequest(NetworkStream ns, out string method, out string path, out string body) {
            method = null; path = null; body = "";
            var ms = new MemoryStream();
            byte[] buf = new byte[4096];
            int headerEnd = -1;
            int contentLength = 0;

            while (headerEnd < 0 && ms.Length < 65536) {
                int n = ns.Read(buf, 0, buf.Length);
                if (n <= 0) return false;
                ms.Write(buf, 0, n);
                byte[] cur = ms.ToArray();
                headerEnd = IndexOfBytes(cur, new byte[] { 13, 10, 13, 10 });
            }
            if (headerEnd < 0) return false;

            byte[] all = ms.ToArray();
            string headerText = Encoding.UTF8.GetString(all, 0, headerEnd);
            string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return false;
            string[] reqLine = lines[0].Split(' ');
            if (reqLine.Length < 2) return false;
            method = reqLine[0].ToUpperInvariant();
            path = reqLine[1];

            for (int i = 1; i < lines.Length; i++) {
                int col = lines[i].IndexOf(':');
                if (col > 0) {
                    string k = lines[i].Substring(0, col).Trim();
                    string v = lines[i].Substring(col + 1).Trim();
                    if (k.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) {
                        int.TryParse(v, out contentLength);
                    }
                }
            }

            int bodyStart = headerEnd + 4;
            int haveBody = all.Length - bodyStart;
            if (contentLength > 0 && contentLength < 4 * 1024 * 1024) {
                var bodyMs = new MemoryStream();
                if (haveBody > 0) bodyMs.Write(all, bodyStart, Math.Min(haveBody, contentLength));
                while (bodyMs.Length < contentLength) {
                    int need = (int)Math.Min(buf.Length, contentLength - bodyMs.Length);
                    int n = ns.Read(buf, 0, need);
                    if (n <= 0) break;
                    bodyMs.Write(buf, 0, n);
                }
                body = Encoding.UTF8.GetString(bodyMs.ToArray());
            }
            return true;
        }

        private static int IndexOfBytes(byte[] hay, byte[] needle) {
            for (int i = 0; i <= hay.Length - needle.Length; i++) {
                bool ok = true;
                for (int j = 0; j < needle.Length; j++) {
                    if (hay[i + j] != needle[j]) { ok = false; break; }
                }
                if (ok) return i;
            }
            return -1;
        }

        private static void WriteHttpResponse(NetworkStream ns, int statusCode, string jsonBody) {
            string statusText = statusCode == 200 ? "OK" : (statusCode == 404 ? "Not Found" : (statusCode == 400 ? "Bad Request" : "Error"));
            byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody ?? "{}");
            string headers = string.Format(
                "HTTP/1.1 {0} {1}\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {2}\r\nConnection: close\r\n\r\n",
                statusCode, statusText, bodyBytes.Length);
            byte[] hdrBytes = Encoding.ASCII.GetBytes(headers);
            ns.Write(hdrBytes, 0, hdrBytes.Length);
            ns.Write(bodyBytes, 0, bodyBytes.Length);
            ns.Flush();
        }
    }
}
