using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Poe2LootCompanion {
    public class TooltipOcrResult {
        public bool HasTooltip { get; set; }
        public string SkipReason { get; set; }
        public List<string> Lines { get; set; }
        public List<OcrLineInfo> LineInfos { get; set; }
        public ItemRarity DetectedRarity { get; set; }
        public Rectangle TooltipBoxScreen { get; set; }
        public bool FlavorTrimmed { get; set; }
        public int TrimmedPixelsY { get; set; }
        public long ElapsedMs { get; set; }
        public double TooltipBoxMs { get; set; }
        public double PreCropMs { get; set; }
        public double UpscaleMs { get; set; }
        public double WinRtOcrMs { get; set; }
        public double ColorTagMs { get; set; }

        public TooltipOcrResult() {
            Lines = new List<string>();
            LineInfos = new List<OcrLineInfo>();
        }
    }

    public class OcrEngineWrapper {
        private readonly OcrEngine _engine;

        public OcrEngineWrapper() {
            _engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"))
                      ?? OcrEngine.TryCreateFromUserProfileLanguages();
            if (_engine == null) {
                throw new InvalidOperationException("Windows OCR engine (en-US) is not available on this system.");
            }
        }

        public string LanguageTag {
            get { return _engine.RecognizerLanguage.LanguageTag; }
        }

        // Auto-detects whether the left Stash panel is Quad (24x24) or Normal (12x12) using fast LockBits (~1ms vs 32ms GetPixel!).
        // Returns null if stash grid lines are not clearly visible.
        public bool? DetectStashIsQuad(Bitmap fullScreen, GridConfig stashRef, int refW, int refH) {
            Rectangle b = stashRef.GetScaledBounds(fullScreen.Width, fullScreen.Height, refW, refH);
            if (b.Width < 200 || b.Height < 200) return null;

            int roiX = Math.Max(0, b.X + 15);
            int roiY = Math.Max(0, b.Y);
            int roiR = Math.Min(fullScreen.Width, b.Right - 15);
            int roiB = Math.Min(fullScreen.Height, b.Bottom);
            if (roiR <= roiX + 40 || roiB <= roiY + 40) return null;
            var roi = new Rectangle(roiX, roiY, roiR - roiX, roiB - roiY);

            double oddEdge = 0, evenEdge = 0;
            int oddN = 0, evenN = 0;

            var data = fullScreen.LockBits(roi, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                int stride = data.Stride;
                byte[] px = new byte[Math.Abs(stride) * roi.Height];
                Marshal.Copy(data.Scan0, px, 0, px.Length);

                for (int k = 1; k < 24; k++) {
                    int yLine = b.Y + (int)Math.Round(k * (double)b.Height / 24.0);
                    int ly = yLine - roi.Top;
                    if (ly < 4 || ly >= roi.Height - 4) continue;
                    int off1 = ly * stride;
                    int off2 = (ly - 3) * stride;
                    int off3 = (ly + 3) * stride;

                    double diffSum = 0;
                    int samples = 0;
                    for (int lx = 0; lx < roi.Width; lx += 4) {
                        int xOff = lx * 4;
                        int b1 = px[off1 + xOff] + px[off1 + xOff + 1] + px[off1 + xOff + 2];
                        int b2 = px[off2 + xOff] + px[off2 + xOff + 1] + px[off2 + xOff + 2];
                        int b3 = px[off3 + xOff] + px[off3 + xOff + 1] + px[off3 + xOff + 2];
                        if (b1 < 75 && b2 < 75 && b3 < 75) {
                            diffSum += Math.Abs(b1 - (b2 + b3) / 2.0);
                            samples++;
                        }
                    }
                    if (samples >= 24) {
                        double avg = diffSum / samples;
                        if (k % 2 == 1) { oddEdge += avg; oddN++; }
                        else { evenEdge += avg; evenN++; }
                    }
                }
            } finally {
                fullScreen.UnlockBits(data);
            }

            if (evenN < 5) return null;
            double evenAvg = evenEdge / evenN;
            if (evenAvg < 6.5) return null;
            double oddAvg = oddN > 0 ? oddEdge / oddN : 0;
            double ratio = oddAvg / evenAvg;
            return ratio >= 0.55;
        }

        // Fast LockBits sub-rectangle crop (~1ms vs ~30ms for Bitmap.Clone on 1920x1080!)
        private static Bitmap CropRectFast(Bitmap src, Rectangle rect) {
            var dst = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
            var sData = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var dData = dst.LockBits(new Rectangle(0, 0, rect.Width, rect.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try {
                int rowBytes = rect.Width * 4;
                byte[] rowBuf = new byte[rowBytes];
                for (int y = 0; y < rect.Height; y++) {
                    Marshal.Copy(IntPtr.Add(sData.Scan0, y * sData.Stride), rowBuf, 0, rowBytes);
                    Marshal.Copy(rowBuf, 0, IntPtr.Add(dData.Scan0, y * dData.Stride), rowBytes);
                }
            } finally {
                dst.UnlockBits(dData);
                src.UnlockBits(sData);
            }
            return dst;
        }

        public Bitmap CaptureFullScreen(int screenW, int screenH) {
            var bmp = new Bitmap(screenW, screenH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp)) {
                g.CopyFromScreen(0, 0, 0, 0, new Size(screenW, screenH), CopyPixelOperation.SourceCopy);
            }
            return bmp;
        }

        // Ultra-fast (<0.05ms) check for Windows 11 DWM DirectFlip / MPO all-black captures on GeForce NOW
        public static bool IsFrameAllBlack(Bitmap bmp) {
            if (bmp == null || bmp.Width < 100 || bmp.Height < 100) return true;
            int stepX = Math.Max(1, bmp.Width / 6);
            int stepY = Math.Max(1, bmp.Height / 6);
            for (int y = stepY / 2; y < bmp.Height - 10; y += stepY) {
                for (int x = stepX / 2; x < bmp.Width - 10; x += stepX) {
                    Color c = bmp.GetPixel(x, y);
                    if (c.R > 4 || c.G > 4 || c.B > 4) return false;
                }
            }
            return true;
        }

        public TooltipOcrResult RecognizeFromFullBitmap(Bitmap fullScreen, Rectangle hoveredCell, bool isLeftPanel, string debugSaveDir, bool useColorSegmentation = true, OcrDebugTrace debugTrace = null) {
            var swTotal = System.Diagnostics.Stopwatch.StartNew();
            var swStage = System.Diagnostics.Stopwatch.StartNew();
            var output = new TooltipOcrResult();

            Rectangle tooltipBox = FindBestTooltipBox(fullScreen, hoveredCell, isLeftPanel, debugTrace);
            output.TooltipBoxMs = swStage.Elapsed.TotalMilliseconds;
            if (tooltipBox.IsEmpty) {
                output.HasTooltip = false;
                output.SkipReason = "No dark tooltip panel with text found near cell " + hoveredCell;
                output.ElapsedMs = swTotal.ElapsedMilliseconds;
                return output;
            }

            output.HasTooltip = true;
            output.TooltipBoxScreen = tooltipBox;

            swStage.Restart();
            using (var crop = useColorSegmentation
                ? CropRectFast(fullScreen, tooltipBox)
                : fullScreen.Clone(tooltipBox, PixelFormat.Format32bppArgb)) {
                OcrLineColorClass[] rowTextColors = null;
                OcrBadgeColorClass[] rowBadgeColors = null;
                Bitmap ocrSource = crop;
                Bitmap trimmedCrop = null;

                if (useColorSegmentation) {
                    int trimY;
                    output.DetectedRarity = AnalyzeCropColorsFast(crop, out rowTextColors, out rowBadgeColors, out trimY);
                    if (trimY > 0 && trimY < crop.Height - 16) {
                        trimmedCrop = CropRectFast(crop, new Rectangle(0, 0, crop.Width, trimY));
                        ocrSource = trimmedCrop;
                        output.FlavorTrimmed = true;
                        output.TrimmedPixelsY = crop.Height - trimY;
                    }
                } else {
                    output.DetectedRarity = DetectRarityFromHeader(crop);
                }

                if (debugTrace != null) {
                    try { debugTrace.CropClone = CropRectFast(ocrSource, new Rectangle(0, 0, ocrSource.Width, ocrSource.Height)); } catch { }
                }

                if (!string.IsNullOrEmpty(debugSaveDir)) {
                    try {
                        if (!Directory.Exists(debugSaveDir)) Directory.CreateDirectory(debugSaveDir);
                        string fname = Path.Combine(debugSaveDir, "crop_" + DateTime.Now.ToString("HHmmss_fff") + ".png");
                        ocrSource.Save(fname, ImageFormat.Png);
                    } catch { }
                }
                output.PreCropMs = swStage.Elapsed.TotalMilliseconds;

                try {
                    swStage.Restart();
                    using (var enhanced = UpscaleAndEnhance(ocrSource, 2)) {
                        output.UpscaleMs = swStage.Elapsed.TotalMilliseconds;
                        if (debugTrace != null) {
                            try { debugTrace.EnhancedClone = CropRectFast(enhanced, new Rectangle(0, 0, enhanced.Width, enhanced.Height)); } catch { }
                        }

                        swStage.Restart();
                        OcrResult ocrRes;
                        using (var sbmp = ToSoftwareBitmap(enhanced)) {
                            ocrRes = AwaitWinRT(_engine.RecognizeAsync(sbmp));
                        }
                        output.WinRtOcrMs = swStage.Elapsed.TotalMilliseconds;

                        swStage.Restart();
                        foreach (var line in ocrRes.Lines) {
                            string txt = line.Text != null ? line.Text.Trim() : "";
                            if (txt.Length == 0) continue;

                            int yTop1x, yBot1x;
                            GetLineYRange1x(line, 2.0, ocrSource.Height, out yTop1x, out yBot1x);

                            // Targeted micro-OCR rescue for Alt-Inspect lines whose leading "+45(41-45)%" token was
                            // dropped by WinRT OCR (e.g. "TO LIGHTNING RESISTANCE" -> "+45% TO LIGHTNING RESISTANCE")!
                            if (NeedsLeadingValueRescue(txt)) {
                                string rescued = TryRescueLeadingValue(ocrSource, line, 2.0, yTop1x, yBot1x, txt);
                                if (!string.IsNullOrEmpty(rescued)) {
                                    Logger.Debug("OCR leading-value rescue: '" + txt + "' -> '" + rescued + "'");
                                    txt = rescued;
                                }
                            }

                            output.Lines.Add(txt);

                            if (useColorSegmentation && rowTextColors != null) {
                                int cy = (yTop1x + yBot1x) / 2;
                                var tCol = PickDominantRowColor(rowTextColors, yTop1x, yBot1x);
                                var bCol = PickDominantBadgeColor(rowBadgeColors, yTop1x, yBot1x);
                                output.LineInfos.Add(new OcrLineInfo {
                                    Text = txt,
                                    TextColor = tCol,
                                    BadgeColor = bCol,
                                    CenterY = cy
                                });
                            }
                        }
                        output.ColorTagMs = swStage.Elapsed.TotalMilliseconds;
                    }
                } finally {
                    if (trimmedCrop != null) trimmedCrop.Dispose();
                }
            }

            swTotal.Stop();
            output.ElapsedMs = swTotal.ElapsedMilliseconds;
            return output;
        }

        private static bool NeedsLeadingValueRescue(string txt) {
            if (string.IsNullOrEmpty(txt) || txt.Length < 8) return false;
            string up = txt.ToUpperInvariant();
            // Handle partially clipped Alt-Inspect ranges like "43)% OF ARMOUR ALSO APPLIES TO ELEMENTAL DAMAGE"
            if (System.Text.RegularExpressions.Regex.IsMatch(up, @"^\d+\)?%\s+OF\s+ARMOUR\s+ALSO\s+APPLIES")) {
                return true;
            }
            char c0 = txt[0];
            if (char.IsDigit(c0) || c0 == '+' || c0 == '-') return false;
            if (up.StartsWith("TO FIRE RESISTANCE") || up.StartsWith("TO COLD RESISTANCE") ||
                up.StartsWith("TO LIGHTNING RESISTANCE") || up.StartsWith("TO CHAOS RESISTANCE") ||
                up.StartsWith("TO ALL ELEMENTAL RESISTANCE") || up.StartsWith("TO MAXIMUM ") ||
                up.StartsWith("TO STRENGTH") || up.StartsWith("TO DEXTERITY") || up.StartsWith("TO INTELLIGENCE") ||
                up.StartsWith("TO ALL ATTRIBUTES") || up.StartsWith("TO SPIRIT") ||
                up.StartsWith("TO EVASION RATING") || up.StartsWith("TO ARMOUR") ||
                up.StartsWith("TO LEVEL OF ALL ") || up.StartsWith("TO CRITICAL ") ||
                up.StartsWith("OF ARMOUR ALSO APPLIES") ||
                up.StartsWith("INCREASED ") || up.StartsWith("REDUCED ")) {
                return true;
            }
            return false;
        }

        private string TryRescueLeadingValue(Bitmap ocrSource, OcrLine line, double scale, int yTop1x, int yBot1x, string tailTxt) {
            if (ocrSource == null || line == null || line.Words == null || line.Words.Count == 0) return null;
            double minX = double.MaxValue, maxX = 0;
            for (int i = 0; i < line.Words.Count; i++) {
                var wr = line.Words[i].BoundingRect;
                if (wr.X < minX) minX = wr.X;
                if (wr.X + wr.Width > maxX) maxX = wr.X + wr.Width;
            }
            if (minX == double.MaxValue) return null;
            int word0Left1x = (int)Math.Floor(minX / scale);
            int lineRight1x = Math.Min(ocrSource.Width, (int)Math.Ceiling(maxX / scale) + 12);
            if (word0Left1x < 18) return null;

            int sy1 = Math.Max(0, yTop1x - 4);
            int sy2 = Math.Min(ocrSource.Height, yBot1x + 5);
            int ch = sy2 - sy1;
            if (ch < 8) return null;

            // Scan bright text columns strictly left of word0 ("TO" / "INCREASED") to locate the dropped token "+45(41-45)%"!
            int scanL = Math.Max(0, word0Left1x - 150);
            int scanR = Math.Min(ocrSource.Width - 1, word0Left1x - 2);
            int scanW = scanR - scanL + 1;
            if (scanW < 14) return null;

            int[] colBright = new int[scanW];
            int[] colMinY = new int[scanW];
            int[] colMaxY = new int[scanW];
            for (int x = 0; x < scanW; x++) { colMinY[x] = ch; colMaxY[x] = -1; }

            var sData = ocrSource.LockBits(new Rectangle(scanL, sy1, scanW, ch), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                int stride = sData.Stride;
                byte[] px = new byte[Math.Abs(stride) * ch];
                Marshal.Copy(sData.Scan0, px, 0, px.Length);
                for (int y = 0; y < ch; y++) {
                    int off = y * stride;
                    for (int x = 0; x < scanW; x++) {
                        int i = off + x * 4;
                        int maxc = Math.Max(px[i + 2], Math.Max(px[i + 1], px[i]));
                        if (maxc >= 90) {
                            colBright[x]++;
                            if (y < colMinY[x]) colMinY[x] = y;
                            if (y > colMaxY[x]) colMaxY[x] = y;
                        }
                    }
                }
            } finally {
                ocrSource.UnlockBits(sData);
            }

            // Walk left from word0Left1x to find the contiguous non-empty token immediately before "TO" (allowing <= 4px kerning gaps)
            int tokR = scanW - 1;
            while (tokR >= 0 && colBright[tokR] == 0) tokR--;
            if (tokR < 8) return null;
            int tokL = tokR;
            int gap = 0;
            for (int x = tokR; x >= 0; x--) {
                if (colBright[x] > 0) { tokL = x; gap = 0; }
                else {
                    gap++;
                    if (gap > 5) break;
                }
            }
            int tokW = tokR - tokL + 1;
            if (tokW < 12) return null;

            // Locate the '(' parenthesis inside "+45(41-45)%" (between 18% and 55% of token width):
            // In PoE2 Fontin, '(' is distinctly taller (extends lower/higher than digits) OR we mask out the right 62% of wide Alt-range tokens (>= 52px)!
            int cutLocal = -1;
            if (tokW >= 46) {
                int searchA = tokL + Math.Max(8, (int)(tokW * 0.16));
                int searchB = tokL + Math.Min(tokW - 20, (int)(tokW * 0.54));
                int bestSpan = -1, bestX = -1;
                for (int x = searchA; x <= searchB; x++) {
                    if (colBright[x] == 0) continue;
                    int span = colMaxY[x] - colMinY[x] + 1;
                    // '(' extends below digit baseline and is thin (<= 4px wide)
                    if (span > bestSpan) {
                        bestSpan = span;
                        bestX = x;
                    }
                }
                if (bestX > tokL + 6) {
                    // Back up to start of the '(' glyph so none of '(' touches the rolled digit!
                    int gx = bestX;
                    while (gx > tokL + 6 && colBright[gx - 1] > 0 && (bestX - gx) < 3) gx--;
                    cutLocal = gx;
                } else {
                    cutLocal = tokL + (int)(tokW * 0.36);
                }
            }

            // Build a single full-line strip "[rolledDigits]   [TO LIGHTNING RESISTANCE]" (keeping English word context so WinRT OCR NEVER returns empty!)
            int fullX1 = Math.Max(0, scanL + tokL - 10);
            int fullW = Math.Max(40, lineRight1x - fullX1);
            using (var lineStrip = CropRectFast(ocrSource, new Rectangle(fullX1, sy1, fullW, ch))) {
                // Erase ONLY the "(min-max)%" range portion inside the token so WinRT OCR sees clean "+27   TO LIGHTNING RESISTANCE"!
                if (cutLocal > tokL) {
                    int eraseX1 = Math.Max(0, (scanL + cutLocal) - fullX1);
                    int eraseX2 = Math.Min(lineStrip.Width - 1, (scanL + tokR + 2) - fullX1);
                    if (eraseX2 > eraseX1) {
                        using (var g = Graphics.FromImage(lineStrip))
                        using (var black = new SolidBrush(Color.Black)) {
                            g.FillRectangle(black, eraseX1, 0, eraseX2 - eraseX1 + 1, lineStrip.Height);
                        }
                    }
                }

                // Upscale 3x (White-on-Black with black margin, matching WinRT's best PoE2 mode) and OCR the cleaned single line!
                string cleanedLine = RunMicroOcrLine(lineStrip, 3, 20);
                string num = ExtractRescuedNumber(cleanedLine);
                if (string.IsNullOrEmpty(num)) {
                    // Fallback: 3x Black-on-White on the same cleaned full line
                    cleanedLine = RunMicroOcrBlackOnWhite(lineStrip, 3, 52, 20);
                    num = ExtractRescuedNumber(cleanedLine);
                }
                if (string.IsNullOrEmpty(num)) return null;

                string cleanTail = System.Text.RegularExpressions.Regex.Replace(tailTxt, @"^\d+\)?%\s+", "");
                string up = cleanTail.ToUpperInvariant();
                bool isPct = up.StartsWith("INCREASED ") || up.StartsWith("REDUCED ") ||
                             up.StartsWith("OF ARMOUR ALSO APPLIES") ||
                             up.Contains("RESISTANCE") || up.Contains("CRITICAL");
                bool isPlus = up.StartsWith("TO ") || up.StartsWith("OF ARMOUR ALSO APPLIES");
                return (isPlus ? "+" : "") + num + (isPct ? "% " : " ") + cleanTail;
            }
        }

        private string RunMicroOcrLine(Bitmap strip, int scale, int padPx) {
            int sw = strip.Width * scale;
            int sh = strip.Height * scale;
            int fw = sw + padPx * 2;
            int fh = sh + padPx * 2;
            using (var bmp = new Bitmap(fw, fh, PixelFormat.Format32bppArgb)) {
                using (var g = Graphics.FromImage(bmp)) {
                    g.Clear(Color.Black);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(strip, new Rectangle(padPx, padPx, sw, sh), new Rectangle(0, 0, strip.Width, strip.Height), GraphicsUnit.Pixel);
                }
                var data = bmp.LockBits(new Rectangle(padPx, padPx, sw, sh), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                try {
                    int stride = data.Stride;
                    byte[] px = new byte[Math.Abs(stride) * sh];
                    Marshal.Copy(data.Scan0, px, 0, px.Length);
                    for (int y = 0; y < sh; y++) {
                        int off = y * stride;
                        for (int x = 0; x < sw; x++) {
                            int i = off + x * 4;
                            int maxc = Math.Max(px[i + 2], Math.Max(px[i + 1], px[i]));
                            int v = maxc < 48 ? 0 : Math.Min(255, (maxc - 44) * 255 / 165);
                            px[i] = px[i + 1] = px[i + 2] = (byte)v;
                            px[i + 3] = 255;
                        }
                    }
                    Marshal.Copy(px, 0, data.Scan0, px.Length);
                } finally {
                    bmp.UnlockBits(data);
                }
                using (var sbmp = ToSoftwareBitmap(bmp)) {
                    var res = AwaitWinRT(_engine.RecognizeAsync(sbmp));
                    if (res == null || res.Lines == null || res.Lines.Count == 0) return "";
                    var parts = new List<string>();
                    foreach (var l in res.Lines) {
                        if (!string.IsNullOrEmpty(l.Text)) parts.Add(l.Text.Trim());
                    }
                    return string.Join(" ", parts.ToArray());
                }
            }
        }

        private string RunMicroOcrBlackOnWhite(Bitmap strip, int scale, int minMaxc, int padPx) {
            int sw = strip.Width * scale;
            int sh = strip.Height * scale;
            int fw = sw + padPx * 2;
            int fh = sh + padPx * 2;
            using (var bmp = new Bitmap(fw, fh, PixelFormat.Format32bppArgb)) {
                using (var g = Graphics.FromImage(bmp)) {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(strip, new Rectangle(padPx, padPx, sw, sh), new Rectangle(0, 0, strip.Width, strip.Height), GraphicsUnit.Pixel);
                }
                var data = bmp.LockBits(new Rectangle(padPx, padPx, sw, sh), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                try {
                    int stride = data.Stride;
                    byte[] px = new byte[Math.Abs(stride) * sh];
                    Marshal.Copy(data.Scan0, px, 0, px.Length);
                    int denom = Math.Max(20, 240 - minMaxc);
                    for (int y = 0; y < sh; y++) {
                        int off = y * stride;
                        for (int x = 0; x < sw; x++) {
                            int i = off + x * 4;
                            int b = px[i], g2 = px[i + 1], r = px[i + 2];
                            int maxc = Math.Max(r, Math.Max(g2, b));
                            // Black text on pure White background (native WinRT OCR polarity!)
                            int v = maxc < minMaxc ? 255 : Math.Max(0, 255 - ((maxc - minMaxc) * 255 / denom));
                            px[i] = px[i + 1] = px[i + 2] = (byte)v;
                            px[i + 3] = 255;
                        }
                    }
                    Marshal.Copy(px, 0, data.Scan0, px.Length);
                } finally {
                    bmp.UnlockBits(data);
                }

                using (var sbmp = ToSoftwareBitmap(bmp)) {
                    var res = AwaitWinRT(_engine.RecognizeAsync(sbmp));
                    if (res == null || res.Lines == null || res.Lines.Count == 0) return "";
                    var parts = new List<string>();
                    foreach (var l in res.Lines) {
                        if (!string.IsNullOrEmpty(l.Text)) parts.Add(l.Text.Trim());
                    }
                    return string.Join(" ", parts.ToArray());
                }
            }
        }

        private static string ExtractRescuedNumber(string raw) {
            if (string.IsNullOrEmpty(raw)) return null;
            // Strip any "(min-max)" parenthesized range if Pass 2 read it
            string s = System.Text.RegularExpressions.Regex.Replace(raw, @"\(\s*\d+(?:\.\d+)?\s*[\-–]\s*\d+(?:\.\d+)?\s*\)", " ");
            // Fix classic OCR '96' -> '%'
            s = System.Text.RegularExpressions.Regex.Replace(s, @"(\d{1,3})96\b", "$1%");
            // Prefer the last number immediately before '%' or end-of-strip (closest to "TO ... RESISTANCE")
            var matches = System.Text.RegularExpressions.Regex.Matches(s, @"(?<![A-Za-z0-9])(\d+(?:\.\d+)?)");
            if (matches.Count == 0) return null;
            // If there is a number right at the start of the token (rolled value before range), take the FIRST plausible roll (1..999)
            for (int i = 0; i < matches.Count; i++) {
                double v;
                if (double.TryParse(matches[i].Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) {
                    if (v >= 1 && v <= 999) return matches[i].Groups[1].Value;
                }
            }
            return null;
        }

        private static void GetLineYRange1x(OcrLine line, double scale, int maxH, out int yTop, out int yBot) {
            double minY = double.MaxValue, maxY = double.MinValue;
            if (line.Words != null && line.Words.Count > 0) {
                for (int i = 0; i < line.Words.Count; i++) {
                    var r = line.Words[i].BoundingRect;
                    if (r.Y < minY) minY = r.Y;
                    if (r.Y + r.Height > maxY) maxY = r.Y + r.Height;
                }
            }
            if (minY == double.MaxValue) {
                yTop = 0; yBot = 0; return;
            }
            yTop = Math.Max(0, Math.Min(maxH - 1, (int)Math.Floor(minY / scale)));
            yBot = Math.Max(yTop, Math.Min(maxH - 1, (int)Math.Ceiling(maxY / scale)));
        }

        private static OcrLineColorClass PickDominantRowColor(OcrLineColorClass[] rows, int y1, int y2) {
            int[] counts = new int[8];
            for (int y = y1; y <= y2; y++) {
                counts[(int)rows[y]]++;
            }
            // Prefer specific colored mod classes over Unknown when tied
            int bestIdx = 0, bestVal = 0;
            for (int c = 1; c < counts.Length; c++) {
                if (counts[c] > bestVal) {
                    bestVal = counts[c];
                    bestIdx = c;
                }
            }
            return bestVal > 0 ? (OcrLineColorClass)bestIdx : OcrLineColorClass.Unknown;
        }

        private static OcrBadgeColorClass PickDominantBadgeColor(OcrBadgeColorClass[] rows, int y1, int y2) {
            int greenCnt = 0, redCnt = 0, grayCnt = 0;
            for (int y = y1; y <= y2; y++) {
                if (rows[y] == OcrBadgeColorClass.GreenDesecrated) greenCnt++;
                else if (rows[y] == OcrBadgeColorClass.RedCoW) redCnt++;
                else if (rows[y] == OcrBadgeColorClass.NeutralGray) grayCnt++;
            }
            if (greenCnt >= 2) return OcrBadgeColorClass.GreenDesecrated;
            if (redCnt >= 2) return OcrBadgeColorClass.RedCoW;
            if (grayCnt >= 2) return OcrBadgeColorClass.NeutralGray;
            return OcrBadgeColorClass.None;
        }

        // Single-pass LockBits analyzer on the 1x tooltip crop (~0.3ms):
        // 1) Computes header rarity (replaces slow GetPixel loop!)
        // 2) Builds per-row text color & right-badge color profile (PoE2 1.0 calibrated RGB signatures)
        // 3) Detects bottom orange-brown Unique flavor lore block so it can be trimmed BEFORE Upscale & WinRT OCR!
        private static ItemRarity AnalyzeCropColorsFast(
            Bitmap crop,
            out OcrLineColorClass[] rowTextColors,
            out OcrBadgeColorClass[] rowBadgeColors,
            out int flavorTrimY) {

            int w = crop.Width;
            int h = crop.Height;
            rowTextColors = new OcrLineColorClass[h];
            rowBadgeColors = new OcrBadgeColorClass[h];
            flavorTrimY = 0;

            int bandH = Math.Min(85, Math.Max(45, h / 3));
            int hdrX1 = w / 6;
            int hdrX2 = w * 5 / 6;
            int bodyX1 = (int)(w * 0.08);
            int bodyX2 = (int)(w * 0.86);
            int badgeX1 = (int)(w * 0.87);
            int badgeX2 = w - 2;

            int rareScore = 0, magicScore = 0, uniqueScore = 0, normalScore = 0;
            int[] flavorRowPx = new int[h];
            int[] nonFlavorModRowPx = new int[h];

            var data = crop.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                int stride = data.Stride;
                byte[] px = new byte[Math.Abs(stride) * h];
                Marshal.Copy(data.Scan0, px, 0, px.Length);

                for (int y = 0; y < h; y++) {
                    int rowOff = y * stride;

                    // 1) Header rarity sampling (every 2nd pixel in top band, exact same formula as DetectRarityFromHeader)
                    if (y < bandH && (y & 1) == 0) {
                        for (int x = hdrX1; x < hdrX2; x += 2) {
                            int idx = rowOff + x * 4;
                            int b = px[idx], g = px[idx + 1], r = px[idx + 2];
                            if (r > 140 && (r - g) >= 32 && (r - b) >= 72 && b < 98) uniqueScore++;
                            else if (r > 165 && g > 140 && Math.Abs(r - g) <= 32 && (r - b) >= 35) rareScore++;
                            else if (b > 170 && g > 100 && r < 160 && (b - r) > 30) magicScore++;
                            else if (r > 175 && g > 175 && b > 175 && Math.Abs(r - b) < 22) normalScore++;
                        }
                    }

                    // 2) Body text color classification (step=2 horizontally for speed: ~0.2ms total!)
                    int cBase = 0, cBlue = 0, cIce = 0, cFrac = 0, cLgt = 0, cRed = 0, cFlav = 0;
                    for (int x = bodyX1; x < bodyX2; x += 2) {
                        int idx = rowOff + x * 4;
                        int b = px[idx], g = px[idx + 1], r = px[idx + 2];
                        int maxc = r > g ? (r > b ? r : b) : (g > b ? g : b);
                        if (maxc < 130) continue;

                        if (b >= 162 && (b - r) >= 34 && (b - g) >= 36) {
                            cBlue++;
                        } else if (r >= 152 && g >= 172 && b >= 184 && (b - r) >= 12 && (b - r) <= 48 && (g - r) >= 6) {
                            cIce++;
                        } else if (r >= 145 && (r - g) >= 52 && (r - b) >= 42 && g <= 115 && b <= 115) {
                            cRed++;
                        } else if (r >= 132 && g >= 58 && g <= 118 && b <= 68 && (r - g) >= 44 && (g - b) >= 24) {
                            cFlav++;
                        } else if (r >= 178 && g >= 158 && b <= 92 && (r - b) >= 105) {
                            cLgt++;
                        } else if (r >= 148 && g >= 144 && b >= 138 && Math.Abs(r - g) <= 13 && Math.Abs(g - b) <= 15 && Math.Abs(r - b) <= 17) {
                            cBase++;
                        } else if (r >= 132 && g >= 115 && b >= 76 && (r - b) >= 10 && (r - b) <= 68 && (r - g) <= 26 && b < r) {
                            cFrac++;
                        }
                    }

                    flavorRowPx[y] = cFlav;
                    nonFlavorModRowPx[y] = cBlue + cIce + cRed + cBase + cFrac + cLgt;

                    int bestC = 0;
                    OcrLineColorClass dom = OcrLineColorClass.Unknown;
                    // Pick dominant bright text class on this row (min 3 sampled bright pixels)
                    if (cBlue > bestC) { bestC = cBlue; dom = OcrLineColorClass.ExplicitBlue; }
                    if (cIce > bestC) { bestC = cIce; dom = OcrLineColorClass.IceBlueCrafted; }
                    if (cBase > bestC) { bestC = cBase; dom = OcrLineColorClass.NeutralBase; }
                    if (cFrac > bestC) { bestC = cFrac; dom = OcrLineColorClass.FracturedGold; }
                    if (cRed > bestC) { bestC = cRed; dom = OcrLineColorClass.CorruptedRed; }
                    if (cFlav > bestC) { bestC = cFlav; dom = OcrLineColorClass.FlavorOrange; }
                    if (cLgt > bestC) { bestC = cLgt; dom = OcrLineColorClass.LightningYellow; }
                    rowTextColors[y] = bestC >= 3 ? dom : OcrLineColorClass.Unknown;

                    // 3) Right-side Alt-Inspect badge color classification (Green=Abyss Desecrated, DarkRed=CoW Forgemarked)
                    if (badgeX2 > badgeX1 + 6) {
                        int bGreen = 0, bRedBg = 0, bGray = 0, bTot = 0;
                        for (int x = badgeX1; x < badgeX2; x += 2) {
                            int idx = rowOff + x * 4;
                            int b = px[idx], g = px[idx + 1], r = px[idx + 2];
                            bTot++;
                            if (g >= 130 && (g - r) >= 15 && (g - b) >= 42) bGreen++;
                            else if (r >= 22 && r <= 82 && (r - g) >= 11 && (r - b) >= 11 && g <= 34 && b <= 34) bRedBg++;
                            else if (r >= 120 && g >= 120 && b >= 115 && Math.Abs(r - b) <= 18) bGray++;
                        }
                        if (bGreen >= 2) rowBadgeColors[y] = OcrBadgeColorClass.GreenDesecrated;
                        else if (bTot > 0 && bRedBg >= Math.Max(4, (int)(bTot * 0.22))) rowBadgeColors[y] = OcrBadgeColorClass.RedCoW;
                        else if (bGray >= 2) rowBadgeColors[y] = OcrBadgeColorClass.NeutralGray;
                    }
                }
            } finally {
                crop.UnlockBits(data);
            }

            // Compute header rarity (identical logic to DetectRarityFromHeader)
            bool uniqueDominatedByWhite = (normalScore >= uniqueScore * 3 && uniqueScore < 80);
            bool rareDominatedByWhite = (normalScore >= rareScore * 3 && rareScore < 80);
            ItemRarity rarity = ItemRarity.Unknown;
            if (!uniqueDominatedByWhite && uniqueScore > rareScore && uniqueScore > magicScore && uniqueScore > 18) rarity = ItemRarity.Unique;
            else if (!rareDominatedByWhite && rareScore >= magicScore && rareScore >= uniqueScore && rareScore > 22) rarity = ItemRarity.Rare;
            else if (magicScore >= rareScore && magicScore >= uniqueScore && magicScore > 20) rarity = ItemRarity.Magic;
            else if (normalScore > 15) rarity = ItemRarity.Normal;
            else if (uniqueScore > rareScore && uniqueScore > magicScore && uniqueScore > 18) rarity = ItemRarity.Unique;
            else if (rareScore >= magicScore && rareScore >= uniqueScore && rareScore > 22) rarity = ItemRarity.Rare;

            // Pre-OCR flavor lore trim for Uniques ONLY:
            // Scan top-down from 52% height for the start of the orange-brown lore block (ignoring any bright hideout pixels in bottom 12px!)
            if (rarity == ItemRarity.Unique && h >= 200) {
                int minCutY = (int)(h * 0.52);
                int maxCheckY = h - 10;
                // Find the last row that clearly contains real mod text (Blue / IceBlue / Red Corrupted)
                int lastRealModY = minCutY - 1;
                for (int y = minCutY; y < maxCheckY; y++) {
                    if (rowTextColors[y] == OcrLineColorClass.ExplicitBlue ||
                        rowTextColors[y] == OcrLineColorClass.IceBlueCrafted ||
                        rowTextColors[y] == OcrLineColorClass.CorruptedRed) {
                        lastRealModY = y;
                    }
                }
                int searchFrom = Math.Max(minCutY, lastRealModY + 6);
                int firstFlavorY = -1;
                int flavorRows = 0;
                for (int y = searchFrom; y < maxCheckY; y++) {
                    if (flavorRowPx[y] >= 3) {
                        if (firstFlavorY < 0) firstFlavorY = y;
                        flavorRows++;
                    }
                }
                if (flavorRows >= 10 && firstFlavorY >= minCutY && firstFlavorY < h - 22) {
                    flavorTrimY = Math.Max(minCutY, firstFlavorY - 6);
                }
            }

            return rarity;
        }

        // Detects the exact hovered item bounding box from PoE2's green hover backdrop!
        // Works on ANY arbitrary item size (1x1, 1x2, 1x3, 1x4, 2x1, 2x2, 2x3, 2x4, ...)
        // and automatically handles BOTH Normal (12x12) and Quad (24x24) Stash + Inventory (12x5).
        public bool TryDetectGreenHoverBox(
            Bitmap hoverBmp,
            GridConfig unifiedGrid,
            int refW,
            int refH,
            Point cursor,
            bool isStash,
            bool? detectedIsQuad,
            out int outCol,
            out int outRow,
            out int outSpanW,
            out int outSpanH,
            out Rectangle outItemRect,
            out bool inferredIsQuad,
            GreenHoverDebugTrace debugTrace = null) {

            outCol = -1; outRow = -1; outSpanW = 0; outSpanH = 0;
            outItemRect = Rectangle.Empty;
            inferredIsQuad = detectedIsQuad.HasValue ? detectedIsQuad.Value : true;

            if (hoverBmp == null || unifiedGrid == null) return false;
            Rectangle gb = unifiedGrid.GetScaledBounds(hoverBmp.Width, hoverBmp.Height, refW, refH);
            if (!gb.Contains(cursor)) return false;

            int cols = unifiedGrid.Cols;
            int rows = unifiedGrid.Rows;
            double cw = (double)gb.Width / cols;
            double ch = (double)gb.Height / rows;
            int curC = Math.Min(cols - 1, Math.Max(0, (int)((cursor.X - gb.X) / cw)));
            int curR = Math.Min(rows - 1, Math.Max(0, (int)((cursor.Y - gb.Y) / ch)));

            int minC = Math.Max(0, curC - 5), maxC = Math.Min(cols - 1, curC + 5);
            int minR = Math.Max(0, curR - 8), maxR = Math.Min(rows - 1, curR + 8);

            // Fast LockBits green-backdrop measurement over the local neighborhood
            int roiX = Math.Max(0, gb.X + (int)Math.Floor(minC * cw));
            int roiY = Math.Max(0, gb.Y + (int)Math.Floor(minR * ch));
            int roiR = Math.Min(hoverBmp.Width, gb.X + (int)Math.Ceiling((maxC + 1) * cw));
            int roiB = Math.Min(hoverBmp.Height, gb.Y + (int)Math.Ceiling((maxR + 1) * ch));
            if (roiR <= roiX || roiB <= roiY) return false;

            var roi = new Rectangle(roiX, roiY, roiR - roiX, roiB - roiY);
            var score = new double[rows, cols];

            // Mask out the user's mouse cursor footprint (critical for bright lime-green custom PoE2 cursors
            // whose anti-aliased edge would otherwise bleed into neighboring 26x26 Quad cells!)
            double sxCur = (double)hoverBmp.Width / Math.Max(1, refW);
            double syCur = (double)hoverBmp.Height / Math.Max(1, refH);
            int curMaskX1 = cursor.X - (int)Math.Round(3 * sxCur);
            int curMaskX2 = cursor.X + (int)Math.Round(26 * sxCur);
            int curMaskY1 = cursor.Y - (int)Math.Round(3 * syCur);
            int curMaskY2 = cursor.Y + (int)Math.Round(30 * syCur);

            var data = hoverBmp.LockBits(roi, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                int stride = data.Stride;
                byte[] px = new byte[Math.Abs(stride) * roi.Height];
                Marshal.Copy(data.Scan0, px, 0, px.Length);

                for (int r = minR; r <= maxR; r++) {
                    int y1 = Math.Max(roi.Top, gb.Y + (int)Math.Round(r * ch) + 1);
                    int y2 = Math.Min(roi.Bottom - 1, gb.Y + (int)Math.Round((r + 1) * ch) - 2);
                    if (y2 < y1) continue;
                    for (int c = minC; c <= maxC; c++) {
                        int x1 = Math.Max(roi.Left, gb.X + (int)Math.Round(c * cw) + 1);
                        int x2 = Math.Min(roi.Right - 1, gb.X + (int)Math.Round((c + 1) * cw) - 2);
                        if (x2 < x1) continue;

                        int strictCnt = 0, looseCnt = 0, total = 0;
                        for (int y = y1; y <= y2; y++) {
                            bool yInCur = (y >= curMaskY1 && y <= curMaskY2);
                            int rowOff = (y - roi.Top) * stride;
                            for (int x = x1; x <= x2; x++) {
                                if (yInCur && x >= curMaskX1 && x <= curMaskX2) continue;
                                int i = rowOff + (x - roi.Left) * 4;
                                int b = px[i], g = px[i + 1], rCh = px[i + 2];
                                total++;
                                // PoE2 dark-green hover backdrop RGB signature: ~(6..18, 28..48, 3..14)
                                // Tightened upper bound (g <= 78, r <= 42) strictly rejects bright lime-green cursors!
                                if (g >= 18 && g <= 64 && rCh <= 28 && b <= 24 && (g - rCh) >= 12 && (g - b) >= 12) {
                                    strictCnt++;
                                } else if (g >= 18 && g <= 78 && rCh <= 42 && b <= 36 && (g - rCh) >= 10 && (g - b) >= 10) {
                                    looseCnt++;
                                }
                            }
                        }
                        if (total >= 8) {
                            score[r, c] = (strictCnt + looseCnt * 0.35) / total;
                        }
                    }
                }
            } finally {
                hoverBmp.UnlockBits(data);
            }

            // Populate 7x7 green-backdrop debug heatmap around cursor cell when debugTrace != null
            if (debugTrace != null) {
                debugTrace.GridName = unifiedGrid.Name;
                debugTrace.Cursor = cursor;
                debugTrace.CursorMask = new Rectangle(curMaskX1, curMaskY1, curMaskX2 - curMaskX1 + 1, curMaskY2 - curMaskY1 + 1);
                debugTrace.CurCol = curC;
                debugTrace.CurRow = curR;
                debugTrace.DetectedIsQuad = detectedIsQuad;
                int hr1 = Math.Max(0, curR - 3), hr2 = Math.Min(rows - 1, curR + 3);
                int hc1 = Math.Max(0, curC - 3), hc2 = Math.Min(cols - 1, curC + 3);
                var hdrSb = new System.Text.StringBuilder("r\\c ");
                for (int c = hc1; c <= hc2; c++) hdrSb.AppendFormat("  c{0:00}  ", c);
                debugTrace.HeatmapRows.Add(hdrSb.ToString());
                for (int r = hr1; r <= hr2; r++) {
                    var sb = new System.Text.StringBuilder();
                    sb.AppendFormat("r{0:00} ", r);
                    for (int c = hc1; c <= hc2; c++) {
                        double scVal = score[r, c];
                        string mark = (r == curR && c == curC) ? "*" : (scVal >= 0.14 ? "+" : " ");
                        sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0}{1:0.00}  ", mark, scVal);
                    }
                    debugTrace.HeatmapRows.Add(sb.ToString());
                }
            }

            // Seed BFS at cursor cell (or 8-connected neighbor if mouse cursor / rune sockets cover most of a tiny 26x26 cell)
            int seedC = curC, seedR = curR;
            if (score[curR, curC] < 0.11) {
                double bestN = score[curR, curC];
                int[] dcs = { -1, 1, 0, 0, -1, 1, -1, 1 };
                int[] drs = { 0, 0, -1, 1, -1, -1, 1, 1 };
                for (int k = 0; k < 8; k++) {
                    int nc = curC + dcs[k], nr = curR + drs[k];
                    if (nc >= minC && nc <= maxC && nr >= minR && nr <= maxR && score[nr, nc] > bestN) {
                        bestN = score[nr, nc];
                        seedC = nc; seedR = nr;
                    }
                }
                if (bestN < 0.14) {
                    if (debugTrace != null) { debugTrace.Found = false; debugTrace.SeedCol = seedC; debugTrace.SeedRow = seedR; }
                    return false;
                }
            }

            // Threshold 0.14 cleanly separates real hover green (0.30..0.96) from non-hovered emerald gems (<=0.10)
            const double greenThresh = 0.14;
            var visited = new bool[rows, cols];
            var q = new Queue<Point>();
            visited[seedR, seedC] = true;
            q.Enqueue(new Point(seedC, seedR));

            int bMinC = seedC, bMaxC = seedC, bMinR = seedR, bMaxR = seedR;
            while (q.Count > 0) {
                var p = q.Dequeue();
                if (p.X < bMinC) bMinC = p.X;
                if (p.X > bMaxC) bMaxC = p.X;
                if (p.Y < bMinR) bMinR = p.Y;
                if (p.Y > bMaxR) bMaxR = p.Y;

                int[] dcs = { -1, 1, 0, 0 };
                int[] drs = { 0, 0, -1, 1 };
                for (int k = 0; k < 4; k++) {
                    int nc = p.X + dcs[k], nr = p.Y + drs[k];
                    if (nc < minC || nc > maxC || nr < minR || nr > maxR) continue;
                    if (visited[nr, nc]) continue;
                    if (score[nr, nc] >= greenThresh) {
                        visited[nr, nc] = true;
                        q.Enqueue(new Point(nc, nr));
                    }
                }
            }

            // Ensure cursor cell itself is included only if it actually shows green tint (>=0.04) and is adjacent
            if (Math.Abs(curC - seedC) + Math.Abs(curR - seedR) <= 1 && score[curR, curC] >= 0.04) {
                if (curC < bMinC) bMinC = curC;
                if (curC > bMaxC) bMaxC = curC;
                if (curR < bMinR) bMinR = curR;
                if (curR > bMaxR) bMaxR = curR;
            }

            // Trim any stray outer edge row/col with weak average green (<0.12) caused by adjacent emerald gems
            while (bMaxC > bMinC) {
                double avg = 0;
                for (int r = bMinR; r <= bMaxR; r++) avg += score[r, bMaxC];
                if (avg / (bMaxR - bMinR + 1) < 0.12 && bMaxC > curC) bMaxC--;
                else break;
            }
            while (bMinC < bMaxC) {
                double avg = 0;
                for (int r = bMinR; r <= bMaxR; r++) avg += score[r, bMinC];
                if (avg / (bMaxR - bMinR + 1) < 0.12 && bMinC < curC) bMinC++;
                else break;
            }
            while (bMaxR > bMinR) {
                double avg = 0;
                for (int c = bMinC; c <= bMaxC; c++) avg += score[bMaxR, c];
                if (avg / (bMaxC - bMinC + 1) < 0.12 && bMaxR > curR) bMaxR--;
                else break;
            }
            while (bMinR < bMaxR) {
                double avg = 0;
                for (int c = bMinC; c <= bMaxC; c++) avg += score[bMinR, c];
                if (avg / (bMaxC - bMinC + 1) < 0.12 && bMinR < curR) bMinR++;
                else break;
            }

            int subW = bMaxC - bMinC + 1;
            int subH = bMaxR - bMinR + 1;

            if (isStash && cols == 24 && rows == 24) {
                // Any odd position or odd span mathematically proves 24x24 Quad Stash!
                bool hasOddDim = (bMinC % 2 == 1) || (bMinR % 2 == 1) || (subW % 2 == 1) || (subH % 2 == 1);
                if (hasOddDim) {
                    inferredIsQuad = true;
                } else if (detectedIsQuad.HasValue) {
                    inferredIsQuad = detectedIsQuad.Value;
                } else {
                    // On a 100%-full stash tab with even 2x2/4x6 bounds: default to Normal 12x12 unless 2x4 sword!
                    inferredIsQuad = (subW == 2 && subH == 4);
                }

                if (!inferredIsQuad) {
                    // Confirmed Normal 12x12: snap to 2x2 Normal Stash cell boundaries & return 12x12 coordinates!
                    int nMinC = bMinC / 2;
                    int nMaxC = bMaxC / 2;
                    int nMinR = bMinR / 2;
                    int nMaxR = bMaxR / 2;
                    int nCurC = curC / 2;
                    int nCurR = curR / 2;
                    while (nMaxC - nMinC + 1 > 2) {
                        if (Math.Abs(nMaxC - nCurC) >= Math.Abs(nMinC - nCurC)) nMaxC--;
                        else nMinC++;
                    }
                    while (nMaxR - nMinR + 1 > 4) {
                        if (Math.Abs(nMaxR - nCurR) >= Math.Abs(nMinR - nCurR)) nMaxR--;
                        else nMinR++;
                    }
                    outCol = nMinC;
                    outRow = nMinR;
                    outSpanW = nMaxC - nMinC + 1;
                    outSpanH = nMaxR - nMinR + 1;
                    outItemRect = unifiedGrid.GetMultiCellRect(
                        nMinC * 2, nMinR * 2, outSpanW * 2, outSpanH * 2,
                        hoverBmp.Width, hoverBmp.Height, refW, refH);
                    if (debugTrace != null) {
                        debugTrace.Found = true; debugTrace.InferredIsQuad = false;
                        debugTrace.SeedCol = seedC; debugTrace.SeedRow = seedR;
                        debugTrace.OutCol = outCol; debugTrace.OutRow = outRow;
                        debugTrace.OutSpanW = outSpanW; debugTrace.OutSpanH = outSpanH;
                        debugTrace.OutItemRect = outItemRect;
                    }
                    return true;
                }
            }

            // Clamp to maximum valid PoE2 item dimensions (no item exceeds 2x4 cells in Inventory or Quad Stash!)
            while (bMaxC - bMinC + 1 > 2) {
                double leftAvg = 0, rightAvg = 0;
                for (int r = bMinR; r <= bMaxR; r++) { leftAvg += score[r, bMinC]; rightAvg += score[r, bMaxC]; }
                if (bMaxC > curC && (bMinC == curC || rightAvg <= leftAvg)) bMaxC--;
                else if (bMinC < curC) bMinC++;
                else bMaxC--;
            }
            while (bMaxR - bMinR + 1 > 4) {
                double topAvg = 0, botAvg = 0;
                for (int c = bMinC; c <= bMaxC; c++) { topAvg += score[bMinR, c]; botAvg += score[bMaxR, c]; }
                if (bMaxR > curR && (bMinR == curR || botAvg <= topAvg)) bMaxR--;
                else if (bMinR < curR) bMinR++;
                else bMaxR--;
            }
            subW = bMaxC - bMinC + 1;
            subH = bMaxR - bMinR + 1;

            outCol = bMinC;
            outRow = bMinR;
            outSpanW = subW;
            outSpanH = subH;
            outItemRect = unifiedGrid.GetMultiCellRect(
                bMinC, bMinR, subW, subH,
                hoverBmp.Width, hoverBmp.Height, refW, refH);
            if (debugTrace != null) {
                debugTrace.Found = true; debugTrace.InferredIsQuad = inferredIsQuad;
                debugTrace.SeedCol = seedC; debugTrace.SeedRow = seedR;
                debugTrace.OutCol = outCol; debugTrace.OutRow = outRow;
                debugTrace.OutSpanW = outSpanW; debugTrace.OutSpanH = outSpanH;
                debugTrace.OutItemRect = outItemRect;
            }
            return true;
        }

        // Universal screen-wide green hover backdrop detector (works ANYWHERE: Merchant NPC shop,
        // Equipped weapon/armour/jewelry slots, Trade window, Ritual, Crafting Bench, or shifted grids!).
        // Samples an 8x8 block grid around the cursor (masking out bright lime cursors), BFS-expands across
        // PoE2's dark-green hover backdrop (bridging 1-block gaps across sword blades/rune sockets), and
        // refines exact pixel boundaries.
        public bool TryDetectFreeGreenHoverBox(Bitmap hoverBmp, Point cursor, out Rectangle outItemRect) {
            outItemRect = Rectangle.Empty;
            if (hoverBmp == null) return false;

            int sw = hoverBmp.Width, sh = hoverBmp.Height;
            if (cursor.X < 0 || cursor.Y < 0 || cursor.X >= sw || cursor.Y >= sh) return false;

            const int halfW = 192;
            const int halfH = 240;
            int rx1 = Math.Max(0, cursor.X - halfW);
            int ry1 = Math.Max(0, cursor.Y - halfH);
            int rx2 = Math.Min(sw, cursor.X + halfW);
            int ry2 = Math.Min(sh, cursor.Y + halfH);
            Rectangle roi = new Rectangle(rx1, ry1, rx2 - rx1, ry2 - ry1);
            if (roi.Width < 32 || roi.Height < 32) return false;

            const int blk = 8;
            int bw = roi.Width / blk;
            int bh = roi.Height / blk;
            if (bw < 4 || bh < 4) return false;

            int curMaskX1 = cursor.X - 8, curMaskX2 = cursor.X + 26;
            int curMaskY1 = cursor.Y - 8, curMaskY2 = cursor.Y + 28;

            double[,] bScore = new double[bh, bw];
            byte[] px;
            int stride;
            var data = hoverBmp.LockBits(roi, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                stride = data.Stride;
                px = new byte[Math.Abs(stride) * roi.Height];
                Marshal.Copy(data.Scan0, px, 0, px.Length);
            } finally {
                hoverBmp.UnlockBits(data);
            }

            for (int by = 0; by < bh; by++) {
                int yStart = by * blk;
                for (int bx = 0; bx < bw; bx++) {
                    int xStart = bx * blk;
                    int strictCnt = 0, looseCnt = 0, total = 0;
                    for (int dy = 0; dy < blk; dy++) {
                        int py = roi.Top + yStart + dy;
                        bool yInCur = (py >= curMaskY1 && py <= curMaskY2);
                        int rowOff = (yStart + dy) * stride;
                        for (int dx = 0; dx < blk; dx++) {
                            int pxScreen = roi.Left + xStart + dx;
                            if (yInCur && pxScreen >= curMaskX1 && pxScreen <= curMaskX2) continue;
                            int i = rowOff + (xStart + dx) * 4;
                            int b = px[i], g = px[i + 1], rCh = px[i + 2];
                            total++;
                            if (g >= 18 && g <= 64 && rCh <= 28 && b <= 24 && (g - rCh) >= 12 && (g - b) >= 12) {
                                strictCnt++;
                            } else if (g >= 18 && g <= 78 && rCh <= 42 && b <= 36 && (g - rCh) >= 10 && (g - b) >= 10) {
                                looseCnt++;
                            }
                        }
                    }
                    if (total >= 8) {
                        bScore[by, bx] = (strictCnt + looseCnt * 0.35) / total;
                    }
                }
            }

            int curBx = Math.Max(0, Math.Min(bw - 1, (cursor.X - roi.Left) / blk));
            int curBy = Math.Max(0, Math.Min(bh - 1, (cursor.Y - roi.Top) / blk));

            // Seed BFS at cursor block or nearest strong green block within 5 blocks (40px)
            int seedX = curBx, seedY = curBy;
            if (bScore[curBy, curBx] < 0.14) {
                double bestD = double.MaxValue;
                bool foundSeed = false;
                for (int r = 1; r <= 5 && !foundSeed; r++) {
                    for (int dy = -r; dy <= r; dy++) {
                        for (int dx = -r; dx <= r; dx++) {
                            int nx = curBx + dx, ny = curBy + dy;
                            if (nx < 0 || nx >= bw || ny < 0 || ny >= bh) continue;
                            if (bScore[ny, nx] >= 0.22) {
                                double d = dx * dx + dy * dy;
                                if (d < bestD) { bestD = d; seedX = nx; seedY = ny; foundSeed = true; }
                            }
                        }
                    }
                }
                if (!foundSeed) return false;
            }

            // BFS across green blocks, bridging up to 2-block gaps (16px) caused by thin blades/sockets
            var visited = new bool[bh, bw];
            var q = new Queue<Point>();
            visited[seedY, seedX] = true;
            q.Enqueue(new Point(seedX, seedY));
            int minBx = seedX, maxBx = seedX, minBy = seedY, maxBy = seedY;
            int greenBlockCount = 0;

            while (q.Count > 0) {
                var p = q.Dequeue();
                greenBlockCount++;
                if (p.X < minBx) minBx = p.X;
                if (p.X > maxBx) maxBx = p.X;
                if (p.Y < minBy) minBy = p.Y;
                if (p.Y > maxBy) maxBy = p.Y;

                for (int dy = -2; dy <= 2; dy++) {
                    for (int dx = -2; dx <= 2; dx++) {
                        if (dx == 0 && dy == 0) continue;
                        if (Math.Abs(dx) + Math.Abs(dy) > 3) continue;
                        int nx = p.X + dx, ny = p.Y + dy;
                        if (nx < 0 || nx >= bw || ny < 0 || ny >= bh || visited[ny, nx]) continue;
                        if (bScore[ny, nx] >= 0.14) {
                            visited[ny, nx] = true;
                            q.Enqueue(new Point(nx, ny));
                        }
                    }
                }
            }

            if (greenBlockCount < 4) return false;

            // Trim weak outer rows/cols of the bounding box (< 0.10 average green)
            while (minBy < maxBy) {
                double sum = 0; int cnt = maxBx - minBx + 1;
                for (int x = minBx; x <= maxBx; x++) sum += bScore[minBy, x];
                if (sum / cnt >= 0.10) break;
                minBy++;
            }
            while (maxBy > minBy) {
                double sum = 0; int cnt = maxBx - minBx + 1;
                for (int x = minBx; x <= maxBx; x++) sum += bScore[maxBy, x];
                if (sum / cnt >= 0.10) break;
                maxBy--;
            }
            while (minBx < maxBx) {
                double sum = 0; int cnt = maxBy - minBy + 1;
                for (int y = minBy; y <= maxBy; y++) sum += bScore[y, minBx];
                if (sum / cnt >= 0.10) break;
                minBx++;
            }
            while (maxBx > minBx) {
                double sum = 0; int cnt = maxBy - minBy + 1;
                for (int y = minBy; y <= maxBy; y++) sum += bScore[y, maxBx];
                if (sum / cnt >= 0.10) break;
                maxBx--;
            }

            // Refine to pixel-exact slot edges inside the ROI
            int pxL = Math.Max(0, minBx * blk - 4);
            int pxR = Math.Min(roi.Width - 1, (maxBx + 1) * blk + 3);
            int pxT = Math.Max(0, minBy * blk - 4);
            int pxB = Math.Min(roi.Height - 1, (maxBy + 1) * blk + 3);

            Func<int, int, bool> isGreenPx = (rx, ry) => {
                int i = ry * stride + rx * 4;
                int b = px[i], g = px[i + 1], rCh = px[i + 2];
                return g >= 18 && g <= 74 && rCh <= 38 && b <= 34 && (g - rCh) >= 10 && (g - b) >= 10;
            };

            while (pxT < pxB - 12) {
                int hit = 0, tot = 0;
                for (int x = pxL; x <= pxR; x += 2) { tot++; if (isGreenPx(x, pxT)) hit++; }
                if (tot > 0 && (double)hit / tot >= 0.14) break;
                pxT++;
            }
            while (pxB > pxT + 12) {
                int hit = 0, tot = 0;
                for (int x = pxL; x <= pxR; x += 2) { tot++; if (isGreenPx(x, pxB)) hit++; }
                if (tot > 0 && (double)hit / tot >= 0.14) break;
                pxB--;
            }
            while (pxL < pxR - 12) {
                int hit = 0, tot = 0;
                for (int y = pxT; y <= pxB; y += 2) { tot++; if (isGreenPx(pxL, y)) hit++; }
                if (tot > 0 && (double)hit / tot >= 0.14) break;
                pxL++;
            }
            while (pxR > pxL + 12) {
                int hit = 0, tot = 0;
                for (int y = pxT; y <= pxB; y += 2) { tot++; if (isGreenPx(pxR, y)) hit++; }
                if (tot > 0 && (double)hit / tot >= 0.14) break;
                pxR--;
            }

            Rectangle rect = new Rectangle(roi.Left + pxL, roi.Top + pxT, pxR - pxL + 1, pxB - pxT + 1);
            if (rect.Width < 20 || rect.Height < 20 || rect.Width > 260 || rect.Height > 360) return false;
            if (!Rectangle.Inflate(rect, 18, 18).Contains(cursor)) return false;

            outItemRect = rect;
            return true;
        }

        // Cross-checks green-backdrop Stash grid (12x12 vs 24x24) with parsed item category (resolves 100%-full tabs!)
        public static void RefineStashGridWithCategory(string category, ref bool isQuad, ref int col, ref int row, ref int spanW, ref int spanH) {
            if (string.IsNullOrEmpty(category)) return;
            string cat = category.ToUpperInvariant();
            bool strictly1x1 = (cat == "RING" || cat == "AMULET" || cat == "JEWEL" || cat == "CURRENCY" || cat == "WAYSTONE" || cat == "TABLET" || cat == "CHARM");
            bool strictly2x2 = (cat == "TALISMAN" || cat == "HELMET" || cat == "GLOVES" || cat == "BOOTS" || cat == "FOCUS" || cat == "BUCKLER");

            if (isQuad && strictly1x1 && (col % 2 == 0) && (row % 2 == 0) &&
                ((spanW == 2 && spanH == 2) || (spanW == 2 && spanH == 1) || (spanW == 1 && spanH == 2))) {
                isQuad = false;
                col /= 2; row /= 2;
                spanW = 1; spanH = 1;
            } else if (!isQuad && strictly2x2 && spanW == 1 && spanH == 1) {
                isQuad = true;
                col *= 2; row *= 2;
                spanW = 2; spanH = 2;
            }
        }

        // Estimates the exact (startCol, startRow) of a multi-slot item (e.g. 2x1, 2x2, 2x3, 2x4)
        // containing (hoveredCol, hoveredRow) using non-black item pixel occupancy and tooltip adjacency.
        public void EstimateMultiSlotPlacement(
            Bitmap fullScreen,
            GridConfig grid,
            int refW,
            int refH,
            int hoveredCol,
            int hoveredRow,
            int slotW,
            int slotH,
            Rectangle tooltipBox,
            out int bestCol,
            out int bestRow) {

            bestCol = hoveredCol;
            bestRow = hoveredRow;
            if (slotW <= 1 && slotH <= 1) return;

            Rectangle gb = grid.GetScaledBounds(fullScreen.Width, fullScreen.Height, refW, refH);
            double cw = (double)gb.Width / grid.Cols;
            double ch = (double)gb.Height / grid.Rows;

            // Precompute occupancy score for cells in neighborhood
            int minC = Math.Max(0, hoveredCol - slotW + 1);
            int maxC = Math.Min(grid.Cols - slotW, hoveredCol);
            int minR = Math.Max(0, hoveredRow - slotH + 1);
            int maxR = Math.Min(grid.Rows - slotH, hoveredRow);

            double bestScore = double.NegativeInfinity;
            for (int c0 = minC; c0 <= maxC; c0++) {
                for (int r0 = minR; r0 <= maxR; r0++) {
                    double score = 0;
                    int filledCells = 0;
                    for (int dc = 0; dc < slotW; dc++) {
                        for (int dr = 0; dr < slotH; dr++) {
                            Rectangle cr = new Rectangle(
                                gb.X + (int)Math.Round((c0 + dc) * cw),
                                gb.Y + (int)Math.Round((r0 + dr) * ch),
                                (int)Math.Round(cw),
                                (int)Math.Round(ch)
                            );
                            double occ = MeasureCellOccupancy(fullScreen, cr);
                            score += occ;
                            if (occ > 0.14) filledCells++;
                        }
                    }

                    Rectangle candRect = grid.GetMultiCellRect(c0, r0, slotW, slotH, fullScreen.Width, fullScreen.Height, refW, refH);

                    // Strong bonus if all cells of the candidate are occupied
                    score += filledCells * 1.5;

                    // Penalize REAL overlap with tooltip box (ignore tiny <8% graze at top edge like Eagle Stinger!)
                    if (!tooltipBox.IsEmpty) {
                        Rectangle inter = Rectangle.Intersect(candRect, tooltipBox);
                        if (!inter.IsEmpty) {
                            double overlapFrac = (double)(inter.Width * inter.Height) / Math.Max(1, candRect.Width * candRect.Height);
                            if (overlapFrac > 0.08) {
                                score -= overlapFrac * 5.0;
                            }
                        }
                        // Bonus if tooltip is directly above this candidate's top edge
                        int vertGap = candRect.Top - tooltipBox.Bottom;
                        if (vertGap >= -12 && vertGap <= 45) {
                            score += 1.2;
                        }
                        // Bonus if tooltip is directly to the right/left of this candidate
                        int rightGap = tooltipBox.Left - candRect.Right;
                        int leftGap = candRect.Left - tooltipBox.Right;
                        if ((rightGap >= -15 && rightGap <= 60) || (leftGap >= -15 && leftGap <= 60)) {
                            score += 1.0;
                        }
                    }

                    // Tie-breaker bonus for natural PoE2 auto-packed alignment (e.g. 2x4 swords at even cols & rows 0,4,8,12,16,20)
                    if (slotW >= 2 && (c0 % slotW == 0)) score += 0.25;
                    if (slotH >= 2 && (r0 % slotH == 0)) score += 0.35;

                    if (score > bestScore) {
                        bestScore = score;
                        bestCol = c0;
                        bestRow = r0;
                    }
                }
            }
        }

        public bool IsRectEmptyBlack(Bitmap bmp, Rectangle cr) {
            if (bmp == null || cr.IsEmpty) return false;
            return MeasureCellOccupancy(bmp, cr) < 0.04;
        }

        private static double MeasureCellOccupancy(Bitmap bmp, Rectangle cr) {
            int padX = Math.Max(2, cr.Width / 6);
            int padY = Math.Max(2, cr.Height / 6);
            int x1 = Math.Max(0, cr.Left + padX);
            int y1 = Math.Max(0, cr.Top + padY);
            int x2 = Math.Min(bmp.Width - 1, cr.Right - padX);
            int y2 = Math.Min(bmp.Height - 1, cr.Bottom - padY);
            if (x2 <= x1 || y2 <= y1) return 0;

            int nonDark = 0, total = 0;
            for (int y = y1; y <= y2; y += 2) {
                for (int x = x1; x <= x2; x += 2) {
                    Color c = bmp.GetPixel(x, y);
                    total++;
                    if (c.R > 36 || c.G > 36 || c.B > 40) nonDark++;
                }
            }
            return total > 0 ? (double)nonDark / total : 0;
        }

        private static Rectangle FindBestTooltipBox(Bitmap fullScreen, Rectangle hoveredCell, bool isLeftPanel, OcrDebugTrace debugTrace = null) {
            int sw = fullScreen.Width;
            int sh = fullScreen.Height;
            double scaleX = sw / 1920.0;
            double scaleY = sh / 1080.0;

            var regions = new List<Tuple<string, Rectangle>>();

            // Region A: ABOVE hoveredCell (allow +14px graze over top of multi-slot item so tall tooltips like Pragmatism 2x3 never clip!)
            int aboveBottom = Math.Min(sh, hoveredCell.Top + (int)Math.Round(14 * scaleY));
            int aboveH = Math.Min(aboveBottom, (int)Math.Round(740 * scaleY));
            if (aboveH >= (int)Math.Round(70 * scaleY)) {
                int ax1 = isLeftPanel ? 0 : (int)Math.Round(350 * scaleX);
                int ax2 = isLeftPanel ? (int)Math.Round(1580 * scaleX) : sw;
                regions.Add(Tuple.Create("RegionA_Above", new Rectangle(ax1, aboveBottom - aboveH, Math.Max(300, ax2 - ax1), aboveH)));
            }

            // Region B: Strictly BESIDE hoveredCell (Right of hoveredCell for left-side panels, Left for right-side panels/Equipped gear)
            // Tall window (860px) so 2H weapons & body armours (including top-anchored Equipped tooltips at Y=0!) never clip!
            Rectangle altSideRegion = Rectangle.Empty;
            string altSideName = "";
            {
                int sideW = (int)Math.Round(1050 * scaleX);
                int sideH = Math.Min(sh, (int)Math.Round(860 * scaleY));
                int sy = Math.Max(0, Math.Min(sh - sideH, hoveredCell.Bottom - sideH + (int)Math.Round(100 * scaleY)));
                if (hoveredCell.Top < (int)Math.Round(360 * scaleY)) {
                    sy = 0;
                }
                int rightSx = Math.Min(sw - 300, hoveredCell.Right + 2);
                int rightW = Math.Min(sideW, sw - rightSx);
                int leftSx = Math.Max(0, hoveredCell.Left - sideW - 2);
                int leftW = Math.Max(0, hoveredCell.Left - 2 - leftSx);

                if (isLeftPanel) {
                    if (rightW >= (int)Math.Round(300 * scaleX)) regions.Add(Tuple.Create("RegionB_Right", new Rectangle(rightSx, sy, rightW, Math.Min(sideH, sh - sy))));
                    if (leftW >= (int)Math.Round(340 * scaleX)) { altSideName = "RegionB_LeftAlt"; altSideRegion = new Rectangle(leftSx, sy, leftW, Math.Min(sideH, sh - sy)); }
                } else {
                    if (leftW >= (int)Math.Round(300 * scaleX)) regions.Add(Tuple.Create("RegionB_Left", new Rectangle(leftSx, sy, leftW, Math.Min(sideH, sh - sy))));
                    if (rightW >= (int)Math.Round(340 * scaleX)) { altSideName = "RegionB_RightAlt"; altSideRegion = new Rectangle(rightSx, sy, rightW, Math.Min(sideH, sh - sy)); }
                }
            }

            // Region C: Strictly BELOW hoveredCell (top rows of Stash / Merchant / Equipped gear where tooltips may open below)
            if (hoveredCell.Top < (int)Math.Round(360 * scaleY)) {
                int by = hoveredCell.Bottom + 2;
                int bh = Math.Min(sh - by, (int)Math.Round(520 * scaleY));
                if (bh >= (int)Math.Round(100 * scaleY)) {
                    int bx1 = isLeftPanel ? 0 : (int)Math.Round(300 * scaleX);
                    int bx2 = isLeftPanel ? (int)Math.Round(1620 * scaleX) : sw;
                    regions.Add(Tuple.Create("RegionC_Below", new Rectangle(bx1, by, Math.Max(300, bx2 - bx1), bh)));
                }
            }

            Rectangle bestBox = Rectangle.Empty;
            double bestScore = 0;
            foreach (var regPair in regions) {
                double sc;
                Rectangle box = DetectTooltipInWideRegion(fullScreen, regPair.Item2, hoveredCell, isLeftPanel, out sc, regPair.Item1, debugTrace);
                if (!box.IsEmpty && sc > bestScore) {
                    bestScore = sc;
                    bestBox = box;
                }
            }
            // Fallback: only check opposite side if primary Above/Side/Below found nothing (protects Stash/Inv from half-sliced tooltips while supporting mid-screen Trade/Craft UI!)
            if (bestBox.IsEmpty && !altSideRegion.IsEmpty) {
                double altSc;
                Rectangle altBox = DetectTooltipInWideRegion(fullScreen, altSideRegion, hoveredCell, !isLeftPanel, out altSc, altSideName, debugTrace);
                if (!altBox.IsEmpty) bestBox = altBox;
            }
            return bestBox;
        }

        private static Rectangle DetectTooltipInWideRegion(Bitmap fullScreen, Rectangle region, Rectangle hoveredCell, bool isLeftPanel, out double score, string regionName = "", OcrDebugTrace debugTrace = null) {
            score = 0;
            const int step = 4;
            int gw = region.Width / step;
            int gh = region.Height / step;
            if (gw < 60 || gh < 25) return Rectangle.Empty;
            TooltipRegionTrace regTrace = debugTrace != null ? new TooltipRegionTrace { Name = regionName, Bounds = region } : null;
            HashSet<string> seenCandKeys = debugTrace != null ? new HashSet<string>() : null;

            bool[,] dark = new bool[gh, gw];
            bool[,] textLike = new bool[gh, gw];

            var data = fullScreen.LockBits(region, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                int stride = data.Stride;
                byte[] px = new byte[Math.Abs(stride) * region.Height];
                Marshal.Copy(data.Scan0, px, 0, px.Length);

                for (int gy = 0; gy < gh; gy++) {
                    int rowOff = (gy * step) * stride;
                    for (int gx = 0; gx < gw; gx++) {
                        int i = rowOff + (gx * step) * 4;
                        int b = px[i], g = px[i + 1], r = px[i + 2];
                        int maxc = Math.Max(r, Math.Max(g, b));
                        int screenX = region.X + gx * step;
                        // Keep strict (28,28,34) inside Stash/Inventory grids so tooltips never merge with dark grid borders;
                        // over open 3D Hideout (screenX > 665 && screenX < 1265, for BOTH Inventory AND wide Stash tooltips like Polcirkeln!),
                        // allow semi-transparent (42,40,44)!
                        bool isDark = (screenX > 665 && screenX < 1265)
                            ? (r < 42 && g < 40 && b < 44)
                            : (r < 28 && g < 28 && b < 34);
                        if (isDark) {
                            dark[gy, gx] = true;
                        } else if (maxc > 115) {
                            // PoE2 tooltip text colors: mod blue (B>145), silver/gray property text (118..255 neutral), rare gold, unique orange, red corrupted
                            bool isTooltipTextColor =
                                (b > 145 && b >= r - 10) ||                                     // mod blue / white
                                (r >= 118 && g >= 118 && b >= 118 && Math.Abs(r - g) <= 18 && Math.Abs(g - b) <= 18) || // PoE2 gray/silver property labels!
                                (r > 155 && g > 130 && b > 90) ||                               // cream / gold
                                (r > 165 && g >= 55 && g <= 135 && b < 75) ||                   // unique orange / corrupted red
                                (r > 165 && g < 65 && b < 65);                                  // red
                            if (isTooltipTextColor) textLike[gy, gx] = true;
                        }
                    }
                }
            } finally {
                fullScreen.UnlockBits(data);
            }

            // Build integral images for O(1) dark & text density queries
            int[,] darkSum = new int[gh + 1, gw + 1];
            int[,] textSum = new int[gh + 1, gw + 1];
            for (int y = 0; y < gh; y++) {
                int dRow = 0, tRow = 0;
                for (int x = 0; x < gw; x++) {
                    if (dark[y, x]) dRow++;
                    if (textLike[y, x]) tRow++;
                    darkSum[y + 1, x + 1] = darkSum[y, x + 1] + dRow;
                    textSum[y + 1, x + 1] = textSum[y, x + 1] + tRow;
                }
            }

            // Find horizontal dark spans that contain tooltip text on each row
            // A PoE2 tooltip body has dark background (with text inside) of width 340..960px.
            // Scan candidate vertical windows anchored near:
            //   (A) Bottom edge directly above hoveredCell.Top
            //   (B) Left edge directly right of hoveredCell.Right (for Stash tall tooltips) or right edge left of hoveredCell.Left (Inventory)
            Point cellCenter = new Point(hoveredCell.X + hoveredCell.Width / 2, hoveredCell.Y + hoveredCell.Height / 2);

            // Find contiguous dark+text horizontal runs per row (DO NOT prematurely clamp maxSpan before text-column trimming!)
            var rowRuns = new List<Tuple<int, int>>[gh];
            int minSpan = (int)(220 / step);
            for (int y = 0; y < gh; y++) {
                rowRuns[y] = new List<Tuple<int, int>>();
                int curL = -1, nonOk = 0, dCnt = 0;
                for (int x = 0; x < gw; x++) {
                    bool ok = dark[y, x] || textLike[y, x];
                    if (ok) {
                        if (curL == -1) { curL = x; dCnt = 0; }
                        if (dark[y, x]) dCnt++;
                        nonOk = 0;
                    } else {
                        nonOk++;
                        if (curL != -1 && nonOk > 3) {
                            int rEnd = x - nonOk;
                            int len = rEnd - curL + 1;
                            if (len >= minSpan && dCnt >= len * 0.45) {
                                rowRuns[y].Add(Tuple.Create(curL, rEnd));
                            }
                            curL = -1;
                        }
                    }
                }
                if (curL != -1) {
                    int rEnd = gw - 1 - nonOk;
                    int len = rEnd - curL + 1;
                    if (len >= minSpan && dCnt >= len * 0.45) {
                        rowRuns[y].Add(Tuple.Create(curL, rEnd));
                    }
                }
            }

            // Group vertically overlapping runs into 2D candidate dark rectangles
            // Use simple horizontal column-center bucketing (every 40px) to separate side-by-side dark regions (e.g. empty Stash vs right-side Tooltip!)
            Rectangle bestRect = Rectangle.Empty;
            double bestScore = 0;

            int[] anchorXGrid = new int[gw / 8 + 1];
            for (int ax = 0; ax < gw; ax += 8) {
                // Find longest vertical run of rows that have a dark+text span covering column ax
                int y = 0;
                while (y < gh) {
                    Tuple<int, int> r0 = FindRunCovering(rowRuns[y], ax);
                    if (r0 == null) { y++; continue; }
                    int yStart = y;
                    int gap = 0;
                    var ls = new List<int>();
                    var rs = new List<int>();
                    while (y < gh) {
                        Tuple<int, int> ry = FindRunCovering(rowRuns[y], ax);
                        if (ry != null) {
                            // Keep spans whose left/right don't jump wildly from initial span
                            ls.Add(ry.Item1);
                            rs.Add(ry.Item2);
                            gap = 0;
                        } else {
                            gap++;
                            if (gap > 5) break;
                        }
                        y++;
                    }
                    int yEnd = y - gap - 1;
                    int runH = yEnd - yStart + 1;
                    if (runH < (int)(52 / step) || ls.Count < 10) continue;

                    ls.Sort(); rs.Sort();
                    int medL = ls[ls.Count / 2];
                    int medR = rs[rs.Count / 2];

                    // Trim outer pitch-black stash columns that contain zero tooltip text!
                    int trimL = medL;
                    int trimR = medR;
                    while (trimL < trimR - minSpan / 2) {
                        int colT = RectSum(textSum, trimL, yStart, trimL, yEnd);
                        if (colT >= 2) break;
                        trimL++;
                    }
                    while (trimR > trimL + minSpan / 2) {
                        int colT = RectSum(textSum, trimR, yStart, trimR, yEnd);
                        if (colT >= 2) break;
                        trimR--;
                    }
                    // Pad outward slightly to keep full header wings, PREFIX/SUFFIX labels & right-hand T1/T2 tier column!
                    int boxL = Math.Max(medL, trimL - 22);
                    int boxR = Math.Min(medR, trimR + 26);
                    int boxW = boxR - boxL + 1;
                    if (boxW < (int)(260 / step) || boxW > (int)(1260 / step)) continue;

                    // Trim empty pitch-black stash rows at BOTH TOP and BOTTOM!
                    // Critical when a tooltip sits over an empty black Quad Stash (e.g. Balanced Longsword at Y=230..440 with empty stash Y=125..230 above it!)
                    int trimTop = yStart;
                    int trimBot = yEnd;
                    while (trimTop < trimBot - (int)(40 / step)) {
                        if (RectSum(textSum, boxL, trimTop, boxR, trimTop) >= 2) break;
                        trimTop++;
                    }
                    while (trimBot > trimTop + (int)(40 / step)) {
                        if (RectSum(textSum, boxL, trimBot, boxR, trimBot) >= 2) break;
                        trimBot--;
                    }
                    // Now re-trim left/right columns strictly within [trimTop..trimBot] (so stray text above in the stash doesn't widen boxL/boxR!)
                    int rTrimL = boxL, rTrimR = boxR;
                    while (rTrimL < rTrimR - minSpan / 2) {
                        if (RectSum(textSum, rTrimL, trimTop, rTrimL, trimBot) >= 2) break;
                        rTrimL++;
                    }
                    while (rTrimR > rTrimL + minSpan / 2) {
                        if (RectSum(textSum, rTrimR, trimTop, rTrimR, trimBot) >= 2) break;
                        rTrimR--;
                    }

                    // Prevent Stash tab bar ("1 | 2 | 3 | 4 | Trade" at Y=82..126, X<660) from pulling boxL to X=0
                    // on wide Stash tooltips (like Polcirkeln!) that float across into the middle hideout (screenRight > 740).
                    if (isLeftPanel && (region.X + rTrimR * step) > 740 && (region.X + rTrimL * step) < 320) {
                        int belowTabGy = Math.Max(trimTop, (int)Math.Ceiling((132.0 - region.Y) / step));
                        if (belowTabGy < trimBot - 6) {
                            int tabTrimL = rTrimL;
                            while (tabTrimL < rTrimR - minSpan / 2) {
                                if (RectSum(textSum, tabTrimL, belowTabGy, tabTrimL, trimBot) >= 2) break;
                                tabTrimL++;
                            }
                            if (tabTrimL > rTrimL + 8) {
                                rTrimL = tabTrimL;
                            }
                        }
                    }

                    boxL = Math.Max(medL, rTrimL - 22);
                    boxR = Math.Min(medR, rTrimR + 26);
                    boxW = boxR - boxL + 1;
                    if (boxW < (int)(260 / step) || boxW > (int)(1220 / step)) continue;

                    int trimRunH = trimBot - trimTop + 1;
                    if (trimRunH < (int)(40 / step)) continue;

                    // Compute dark & text density inside the trimmed box
                    int totalPx = boxW * trimRunH;
                    int dPx = RectSum(darkSum, boxL, trimTop, boxR, trimBot);
                    int tPx = RectSum(textSum, boxL, trimTop, boxR, trimBot);
                    double darkRatio = (double)dPx / totalPx;
                    double textRatio = (double)tPx / totalPx;

                    int sx = region.X + Math.Max(0, (boxL - 3) * step);
                    // 28 steps = 112px above first text row (and snap to 0 if near screen top) so 2-line Unique/Rare headers never clip!
                    int sy = region.Y + Math.Max(0, (trimTop - 28) * step);
                    if (region.Y == 0 && sy <= 64) sy = 0;
                    int ex = Math.Min(fullScreen.Width, region.X + (boxR + 3) * step);
                    int ey = Math.Min(fullScreen.Height, region.Y + (trimBot + 4) * step);
                    Rectangle screenRect = new Rectangle(sx, sy, ex - sx, ey - sy);
                    double dist = DistancePointToRect(cellCenter, screenRect);

                    if (regTrace != null) regTrace.EvaluatedCount++;

                    string rejectReason = null;
                    double textRowFrac = 0, centerTextRatio = 0, centerRowFrac = 0;
                    int rowsWithText = 0;
                    int colsWithText = 0;

                    if (darkRatio < 0.42) rejectReason = string.Format("dark={0:0.00}<0.42", darkRatio);
                    else if (textRatio < 0.025 || textRatio > 0.45) rejectReason = string.Format("text={0:0.000}", textRatio);
                    else {
                        for (int ry2 = trimTop; ry2 <= trimBot; ry2++) {
                            if (RectSum(textSum, boxL, ry2, boxR, ry2) >= 3) rowsWithText++;
                        }
                        textRowFrac = (double)rowsWithText / trimRunH;
                        if (textRowFrac < 0.33) rejectReason = string.Format("rowFrac={0:0.00}<0.33", textRowFrac);
                        else {
                            int cL = boxL + (int)(boxW * 0.22);
                            int cR = boxR - (int)(boxW * 0.22);
                            int cW = Math.Max(1, cR - cL + 1);
                            int cPx = RectSum(textSum, cL, trimTop, cR, trimBot);
                            centerTextRatio = (double)cPx / (cW * trimRunH);
                            if (centerTextRatio < 0.018) rejectReason = string.Format("centerText={0:0.000}<0.018", centerTextRatio);
                            else {
                                int centerRows = 0;
                                for (int ry2 = trimTop; ry2 <= trimBot; ry2++) {
                                    if (RectSum(textSum, cL, ry2, cR, ry2) >= 2) centerRows++;
                                }
                                centerRowFrac = (double)centerRows / trimRunH;
                                if (centerRowFrac < 0.22) rejectReason = string.Format("centerRows={0:0.00}<0.22", centerRowFrac);
                                else {
                                    for (int rx2 = boxL; rx2 <= boxR; rx2++) {
                                        if (RectSum(textSum, rx2, trimTop, rx2, trimBot) >= 2) colsWithText++;
                                    }
                                    if (colsWithText < 16) rejectReason = string.Format("cols={0}<16", colsWithText);
                                    else if (regionName != "RegionA_Above" && screenRect.Contains(cellCenter)) rejectReason = "containsCellCenter";
                                    else if (regionName == "RegionA_Above" && screenRect.Contains(cellCenter) && screenRect.Bottom > cellCenter.Y + 8) rejectReason = "containsCellCenter";
                                    else if (dist > 340) rejectReason = string.Format("dist={0:0}>340", dist);
                                    else if (screenRect.Top >= 75 && screenRect.Bottom <= 132 && screenRect.Height < 65) rejectReason = "stashTabBar";
                                }
                            }
                        }
                    }

                    if (rejectReason != null) {
                        if (debugTrace != null && seenCandKeys != null && debugTrace.Candidates.Count < 48) {
                            string ck = regionName + ":" + (screenRect.X / 16) + "," + (screenRect.Y / 16) + "," + (screenRect.Width / 16) + "," + (screenRect.Height / 16);
                            if (seenCandKeys.Add(ck)) {
                                debugTrace.Candidates.Add(new TooltipCandidateTrace {
                                    RegionName = regionName, Rect = screenRect, Accepted = false, RejectReason = rejectReason,
                                    Score = 0, DarkRatio = darkRatio, TextRatio = textRatio, CenterTextRatio = centerTextRatio,
                                    TextRowFrac = textRowFrac, CenterRowFrac = centerRowFrac, ColsWithText = colsWithText, Dist = dist
                                });
                            }
                        }
                        continue;
                    }

                    // Cap textRowFrac at 0.65 & reward actual text-row count + full height so a dense 180px bottom sub-slice
                    // of a tall 2x4 weapon tooltip (e.g. Demon Skewer / Apocalypse Slicer) NEVER beats the full 540px tooltip!
                    double candScore = (darkRatio * 80.0) + (Math.Min(0.65, textRowFrac) * 140.0) + (Math.Min(0.22, textRatio) * 260.0)
                                     + Math.Min(90.0, rowsWithText * 1.1)
                                     + Math.Min(70.0, screenRect.Width * 0.08) + Math.Min(75.0, screenRect.Height * 0.14)
                                     - (dist * 0.25);

                    // Penalize inner-edge clipping ONLY when a side region accidentally slices an above-cell tooltip
                    // (do NOT penalize genuine beside-the-cell tooltips on top rows of Stash!)
                    if (screenRect.Bottom <= hoveredCell.Top + 28) {
                        if (region.X > 0 && boxL <= 2) candScore -= 90.0;
                        if (region.Right < fullScreen.Width && boxR >= gw - 3) candScore -= 90.0;
                    }

                    if (regTrace != null) regTrace.AcceptedCount++;
                    if (debugTrace != null && seenCandKeys != null && debugTrace.Candidates.Count < 48) {
                        string ck = "OK:" + regionName + ":" + (screenRect.X / 16) + "," + (screenRect.Y / 16) + "," + (screenRect.Width / 16) + "," + (screenRect.Height / 16);
                        if (seenCandKeys.Add(ck)) {
                            debugTrace.Candidates.Add(new TooltipCandidateTrace {
                                RegionName = regionName, Rect = screenRect, Accepted = true, RejectReason = null,
                                Score = candScore, DarkRatio = darkRatio, TextRatio = textRatio, CenterTextRatio = centerTextRatio,
                                TextRowFrac = textRowFrac, CenterRowFrac = centerRowFrac, ColsWithText = colsWithText, Dist = dist
                            });
                        }
                    }

                    if (candScore > bestScore) {
                        bestScore = candScore;
                        bestRect = screenRect;
                    }
                }
            }

            if (regTrace != null) {
                regTrace.BestRect = bestRect;
                regTrace.BestScore = bestScore;
                debugTrace.Regions.Add(regTrace);
            }

            score = bestScore;
            return bestRect;
        }

        private static Tuple<int, int> FindRunCovering(List<Tuple<int, int>> runs, int x) {
            foreach (var r in runs) {
                if (x >= r.Item1 && x <= r.Item2) return r;
            }
            return null;
        }

        private static int RectSum(int[,] sat, int x1, int y1, int x2, int y2) {
            return sat[y2 + 1, x2 + 1] - sat[y1, x2 + 1] - sat[y2 + 1, x1] + sat[y1, x1];
        }

        private static double DistancePointToRect(Point p, Rectangle r) {
            int dx = Math.Max(r.Left - p.X, Math.Max(0, p.X - r.Right));
            int dy = Math.Max(r.Top - p.Y, Math.Max(0, p.Y - r.Bottom));
            return Math.Sqrt(dx * dx + dy * dy);
        }

        private static ItemRarity DetectRarityFromHeader(Bitmap crop) {
            int bandH = Math.Min(85, Math.Max(45, crop.Height / 3));
            int rareScore = 0, magicScore = 0, uniqueScore = 0, normalScore = 0;

            for (int y = 0; y < bandH && y < crop.Height; y += 2) {
                for (int x = crop.Width / 6; x < crop.Width * 5 / 6; x += 2) {
                    Color c = crop.GetPixel(x, y);
                    // Unique: orange/rust/copper (#AF6025..#E09040 -> R clearly > G by >=32, B low)
                    if (c.R > 140 && (c.R - c.G) >= 32 && (c.R - c.B) >= 72 && c.B < 98) uniqueScore++;
                    // Rare: warm yellow/gold (#FFFF77 / #E5C870 -> R & G both high and close together!)
                    else if (c.R > 165 && c.G > 140 && Math.Abs(c.R - c.G) <= 32 && (c.R - c.B) >= 35) rareScore++;
                    // Magic: bright blue (#8888FF -> B>170, R<160)
                    else if (c.B > 170 && c.G > 100 && c.R < 160 && (c.B - c.R) > 30) magicScore++;
                    // Normal: white/silver
                    else if (c.R > 175 && c.G > 175 && c.B > 175 && Math.Abs(c.R - c.B) < 22) normalScore++;
                }
            }

            // Prevent small stray golden/orange pixels from stash UI above a 1-line white header from overriding strong white Normal text!
            bool uniqueDominatedByWhite = (normalScore >= uniqueScore * 3 && uniqueScore < 80);
            bool rareDominatedByWhite = (normalScore >= rareScore * 3 && rareScore < 80);

            if (!uniqueDominatedByWhite && uniqueScore > rareScore && uniqueScore > magicScore && uniqueScore > 18) return ItemRarity.Unique;
            if (!rareDominatedByWhite && rareScore >= magicScore && rareScore >= uniqueScore && rareScore > 22) return ItemRarity.Rare;
            if (magicScore >= rareScore && magicScore >= uniqueScore && magicScore > 20) return ItemRarity.Magic;
            if (normalScore > 15) return ItemRarity.Normal;
            if (uniqueScore > rareScore && uniqueScore > magicScore && uniqueScore > 18) return ItemRarity.Unique;
            if (rareScore >= magicScore && rareScore >= uniqueScore && rareScore > 22) return ItemRarity.Rare;
            return ItemRarity.Unknown;
        }

        private static Bitmap UpscaleAndEnhance(Bitmap src, int scale) {
            int w = src.Width * scale;
            int h = src.Height * scale;
            var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dst)) {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, w, h), new Rectangle(0, 0, src.Width, src.Height), GraphicsUnit.Pixel);
            }
            var data = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try {
                int bytes = Math.Abs(data.Stride) * h;
                byte[] px = new byte[bytes];
                Marshal.Copy(data.Scan0, px, 0, bytes);
                for (int i = 0; i < bytes; i += 4) {
                    int b = px[i], g2 = px[i + 1], r = px[i + 2];
                    int maxc = Math.Max(r, Math.Max(g2, b));
                    int v = maxc < 48 ? 0 : Math.Min(255, (maxc - 44) * 255 / 165);
                    px[i] = px[i + 1] = px[i + 2] = (byte)v;
                    px[i + 3] = 255;
                }
                Marshal.Copy(px, 0, data.Scan0, bytes);
            } finally {
                dst.UnlockBits(data);
            }
            return dst;
        }

        private static SoftwareBitmap ToSoftwareBitmap(Bitmap bmp) {
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                int bytes = Math.Abs(data.Stride) * bmp.Height;
                byte[] buf = new byte[bytes];
                Marshal.Copy(data.Scan0, buf, 0, bytes);
                using (var writer = new DataWriter()) {
                    writer.WriteBytes(buf);
                    var ibuf = writer.DetachBuffer();
                    return SoftwareBitmap.CreateCopyFromBuffer(ibuf, BitmapPixelFormat.Bgra8, bmp.Width, bmp.Height, BitmapAlphaMode.Premultiplied);
                }
            } finally {
                bmp.UnlockBits(data);
            }
        }

        private static T AwaitWinRT<T>(Windows.Foundation.IAsyncOperation<T> op) {
            var tcs = new TaskCompletionSource<T>();
            op.Completed = (info, status) => {
                if (status == Windows.Foundation.AsyncStatus.Completed) tcs.SetResult(info.GetResults());
                else if (status == Windows.Foundation.AsyncStatus.Error) tcs.SetException(info.ErrorCode);
                else tcs.SetCanceled();
            };
            return tcs.Task.GetAwaiter().GetResult();
        }
    }
}
