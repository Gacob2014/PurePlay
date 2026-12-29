// PurePlay - 字幕模块：解析（SRT / ASS / SSA / VTT）、同名自动匹配、在叠加层上自绘（带投影与描边）
// 最多同时显示两组字幕：第 1 组在下、第 2 组叠在上方。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace PurePlay
{
    public sealed class SubtitleCue
    {
        public double Start;
        public double End;
        public string Text;
    }

    public sealed class SubtitleTrack
    {
        public string Path;
        public string FileName;
        public List<SubtitleCue> Cues = new List<SubtitleCue>();
    }

    public static class SubtitleLoader
    {
        public static readonly string[] Extensions = { ".srt", ".ass", ".ssa", ".vtt" };
        private static readonly string[] ExactPriority = { ".srt", ".ass", ".ssa", ".vtt" };

        private static readonly Regex TimeRe = new Regex(
            @"(\d{1,2}:\d{1,2}:\d{1,2}[.,]\d{1,3}|\d{1,2}:\d{1,2}[.,]\d{1,3})\s*-->\s*(\d{1,2}:\d{1,2}:\d{1,2}[.,]\d{1,3}|\d{1,2}:\d{1,2}[.,]\d{1,3})",
            RegexOptions.Compiled);
        private static readonly Regex TagRe = new Regex(@"<[^>]+>|\{[^}]*\}", RegexOptions.Compiled);
        private static readonly Regex AssOverrideRe = new Regex(@"\{[^}]*\}", RegexOptions.Compiled);

        public static bool IsSubtitleExtension(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return false;
            foreach (string e in Extensions) if (e.Equals(ext, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string ReadText(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            try { return new UTF8Encoding(false, true).GetString(bytes); }
            catch
            {
                try { return Encoding.GetEncoding(936).GetString(bytes); }
                catch { return Encoding.Default.GetString(bytes); }
            }
        }

        public static bool TryLoad(string path, out SubtitleTrack track, out string error)
        {
            track = null;
            error = null;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) { error = "文件不存在"; return false; }
                string content = ReadText(path);
                SubtitleTrack t = new SubtitleTrack();
                t.Path = path;
                t.FileName = System.IO.Path.GetFileName(path);
                string ext = (System.IO.Path.GetExtension(path) ?? "").ToLowerInvariant();
                bool isAss = ext == ".ass" || ext == ".ssa";
                if (!isAss && ext != ".srt" && ext != ".vtt")
                {
                    // 未知扩展名：按内容猜测
                    isAss = content.IndexOf("[Events]", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            content.IndexOf("Dialogue:", StringComparison.OrdinalIgnoreCase) >= 0;
                }
                if (isAss) ParseAss(t, content);
                else ParseTimed(t, content);
                t.Cues.Sort(delegate (SubtitleCue a, SubtitleCue b) { return a.Start.CompareTo(b.Start); });
                if (t.Cues.Count == 0) { error = "未找到有效的字幕内容"; return false; }
                track = t;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static double ParseTime(string s)
        {
            try
            {
                string[] parts = s.Trim().Replace(',', '.').Split(':');
                double total = 0;
                foreach (string p in parts)
                {
                    double v;
                    if (!double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return 0;
                    total = total * 60.0 + v;
                }
                return total;
            }
            catch { return 0; }
        }

        private static string CleanInline(string line)
        {
            if (line == null) return "";
            string s = TagRe.Replace(line, "");
            s = s.Replace("&nbsp;", " ").Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"");
            return s.Trim();
        }

        // SRT / WebVTT
        private static void ParseTimed(SubtitleTrack t, string content)
        {
            string[] lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int i = 0;
            while (i < lines.Length)
            {
                string line = lines[i];
                if (line.IndexOf("-->", StringComparison.Ordinal) >= 0)
                {
                    Match m = TimeRe.Match(line);
                    if (m.Success)
                    {
                        double st = ParseTime(m.Groups[1].Value);
                        double en = ParseTime(m.Groups[2].Value);
                        i++;
                        StringBuilder sb = new StringBuilder();
                        while (i < lines.Length && lines[i].Trim().Length > 0)
                        {
                            // WebVTT 的 NOTE / STYLE 块不会出现在时间轴后；这里按普通文本处理
                            string tl = CleanInline(lines[i]);
                            if (tl.Length > 0)
                            {
                                if (sb.Length > 0) sb.Append('\n');
                                sb.Append(tl);
                            }
                            i++;
                        }
                        string text = sb.ToString().Trim();
                        if (text.Length > 0 && en > st + 0.001)
                            t.Cues.Add(new SubtitleCue { Start = st, End = en, Text = text });
                        continue;
                    }
                }
                i++;
            }
        }

        // ASS / SSA
        private static void ParseAss(SubtitleTrack t, string content)
        {
            string[] lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            bool inEvents = false;
            string[] fmt = null;
            string[] defaultFmt = { "Layer", "Start", "End", "Style", "Name", "MarginL", "MarginR", "MarginV", "Effect", "Text" };
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("["))
                {
                    inEvents = line.Equals("[Events]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inEvents) continue;
                if (line.StartsWith("Format:", StringComparison.OrdinalIgnoreCase))
                {
                    string[] f = line.Substring(7).Split(',');
                    for (int k = 0; k < f.Length; k++) f[k] = f[k].Trim();
                    fmt = f;
                    continue;
                }
                if (!line.StartsWith("Dialogue:", StringComparison.OrdinalIgnoreCase)) continue;
                string[] names = fmt ?? defaultFmt;
                if (names.Length < 3) continue;
                string rest = line.Substring(9).TrimStart();
                string[] parts = rest.Split(new char[] { ',' }, names.Length);
                if (parts.Length < names.Length) continue;
                int iStart = -1, iEnd = -1, iText = names.Length - 1;
                for (int k = 0; k < names.Length; k++)
                {
                    if (names[k].Equals("Start", StringComparison.OrdinalIgnoreCase)) iStart = k;
                    else if (names[k].Equals("End", StringComparison.OrdinalIgnoreCase)) iEnd = k;
                    else if (names[k].Equals("Text", StringComparison.OrdinalIgnoreCase)) iText = k;
                }
                if (iStart < 0 || iEnd < 0) continue;
                double st = ParseTime(parts[iStart]);
                double en = ParseTime(parts[iEnd]);
                string text = parts[iText];
                text = AssOverrideRe.Replace(text, "");
                text = text.Replace("\\N", "\n").Replace("\\n", "\n").Replace("\\h", " ");
                text = TagRe.Replace(text, "");
                // 逐行清理空白
                StringBuilder sb = new StringBuilder();
                foreach (string tl in text.Split('\n'))
                {
                    string c = tl.Trim();
                    if (c.Length == 0) continue;
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append(c);
                }
                string final = sb.ToString();
                if (final.Length > 0 && en > st + 0.001)
                    t.Cues.Add(new SubtitleCue { Start = st, End = en, Text = final });
            }
        }

        /// <summary>
        /// 查找与视频同名的字幕：优先“视频名.srt/.ass/.ssa/.vtt”（精确同名，取一个），
        /// 其余“视频名.xxx.srt”（如 影片.zh.srt、影片.en.srt）按名称排序依次补足，最多 max 个。
        /// </summary>
        public static List<string> FindSameName(string videoPath, int max)
        {
            List<string> res = new List<string>();
            try
            {
                if (string.IsNullOrEmpty(videoPath) || max <= 0) return res;
                string dir = System.IO.Path.GetDirectoryName(videoPath);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return res;
                string baseName = System.IO.Path.GetFileNameWithoutExtension(videoPath);
                if (string.IsNullOrEmpty(baseName)) return res;
                string[] all;
                try { all = Directory.GetFiles(dir); }
                catch { return res; }
                Dictionary<string, string> byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string f in all) byName[System.IO.Path.GetFileName(f)] = f;

                // 1) 精确同名（按格式优先级只取一个）
                foreach (string ext in ExactPriority)
                {
                    string p;
                    if (byName.TryGetValue(baseName + ext, out p))
                    {
                        res.Add(p);
                        break;
                    }
                }
                // 2) “视频名.语言.扩展名”形式（多语言同时显示到两组）
                List<string> fuzzy = new List<string>();
                string prefix = baseName + ".";
                foreach (string f in all)
                {
                    string ext = System.IO.Path.GetExtension(f);
                    if (!IsSubtitleExtension(ext)) continue;
                    string n = System.IO.Path.GetFileNameWithoutExtension(f);
                    if (n.Length > prefix.Length && n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) fuzzy.Add(f);
                }
                fuzzy.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string f in fuzzy)
                {
                    if (res.Count >= max) break;
                    bool dup = false;
                    foreach (string r in res) if (r.Equals(f, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                    if (!dup) res.Add(f);
                }
            }
            catch { }
            return res;
        }
    }

    /// <summary>字幕绘制层：位于视频上方、控件下方，不参与命中测试。带下方投影 + 细描边。</summary>
    public sealed class SubtitleView : FrameworkElement
    {
        private static readonly Brush ShadowBrushNear = Ui.Frozen(Color.FromArgb(210, 0, 0, 0));
        private static readonly Brush ShadowBrushMid = Ui.Frozen(Color.FromArgb(130, 0, 0, 0));
        private static readonly Brush ShadowBrushFar = Ui.Frozen(Color.FromArgb(70, 0, 0, 0));
        private static readonly Brush FillBrush = Ui.Frozen(Color.FromArgb(255, 250, 250, 250));
        private static readonly Brush OutlineBrush = Ui.Frozen(Color.FromArgb(190, 0, 0, 0));
        private static readonly Typeface SubFace = new Typeface(Ui.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        private SubtitleTrack _trackA, _trackB;
        private bool _enabled = true;
        private bool _shown;
        private double _bottomPad = 100;

        private string _textA, _textB;
        private int _idxA = -1, _idxB = -1;

        // 已构建的字形（按 文本+字号+宽度 缓存，避免每帧重建）
        private string _keyA = "", _keyB = "";
        private Geometry _geoA, _geoB;
        private double _hA, _hB;

        public SubtitleView()
        {
            IsHitTestVisible = false;
            Focusable = false;
            HorizontalAlignment = HorizontalAlignment.Stretch;
            VerticalAlignment = VerticalAlignment.Stretch;
            Visibility = Visibility.Visible;
        }

        public void Configure(SubtitleTrack a, SubtitleTrack b)
        {
            _trackA = a;
            _trackB = b;
            _idxA = -1; _idxB = -1;
            _textA = null; _textB = null;
            _keyA = ""; _keyB = "";
            _geoA = null; _geoB = null;
            InvalidateVisual();
        }

        public void SetEnabled(bool on)
        {
            if (_enabled == on) return;
            _enabled = on;
            InvalidateVisual();
        }

        public void SetBottomPad(double pad)
        {
            if (Math.Abs(_bottomPad - pad) < 0.5) return;
            _bottomPad = pad;
            InvalidateVisual();
        }

        private static string CueTextAt(SubtitleTrack track, double pos, ref int idx)
        {
            if (track == null) return null;
            List<SubtitleCue> cues = track.Cues;
            if (cues == null || cues.Count == 0) return null;
            int i = idx;
            if (i < 0 || i > cues.Count) i = 0;
            while (i < cues.Count && cues[i].Start <= pos) i++;
            while (i > 0 && cues[i - 1].Start > pos) i--;
            if (i > 0)
            {
                SubtitleCue cue = cues[i - 1];
                if (pos >= cue.Start && pos < cue.End)
                {
                    idx = i;
                    return cue.Text;
                }
            }
            idx = i;
            return null;
        }

        /// <summary>每个刷新周期（约 50ms）调用：show=false 时隐藏；pos 为当前播放时间（秒）。</summary>
        public void Update(double pos, bool show)
        {
            bool want = show && _enabled && pos >= 0 && (_trackA != null || _trackB != null);
            if (!want)
            {
                if (_shown)
                {
                    _shown = false;
                    InvalidateVisual();
                }
                return;
            }
            string ta = CueTextAt(_trackA, pos, ref _idxA);
            string tb = CueTextAt(_trackB, pos, ref _idxB);
            if (!_shown || ta != _textA || tb != _textB)
            {
                _shown = true;
                _textA = ta;
                _textB = tb;
                InvalidateVisual();
            }
        }

        private Geometry BuildLine(string text, double fs, double maxW, out double height)
        {
            height = 0;
            if (string.IsNullOrEmpty(text)) return null;
            double dpi = 1.0;
            try { dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; } catch { }
            FormattedText ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, SubFace, fs, FillBrush, dpi);
            ft.MaxTextWidth = Math.Max(40, maxW);
            ft.TextAlignment = TextAlignment.Center;
            ft.LineHeight = fs * 1.28;
            height = ft.Height;
            Geometry g = ft.BuildGeometry(new Point(0, 0));
            if (g != null && g.CanFreeze) g.Freeze();
            return g;
        }

        private void DrawShadowed(DrawingContext dc, Geometry geo, double fs, double x, double y)
        {
            double depth = Math.Max(1.8, fs * 0.095);
            // 投影：三层叠加（越远越淡），整体落在字形下方
            dc.PushTransform(new TranslateTransform(x, y + depth * 3.1));
            dc.DrawGeometry(ShadowBrushFar, null, geo);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(x, y + depth * 1.9));
            dc.DrawGeometry(ShadowBrushMid, null, geo);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(x + depth * 0.12, y + depth * 0.85));
            dc.DrawGeometry(ShadowBrushNear, null, geo);
            dc.Pop();
            // 主体：细描边 + 白色填充
            Pen outline = new Pen(OutlineBrush, Math.Max(1.2, fs * 0.05));
            outline.LineJoin = PenLineJoin.Round;
            dc.PushTransform(new TranslateTransform(x, y));
            dc.DrawGeometry(FillBrush, outline, geo);
            dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (!_shown || !_enabled || w < 40 || h < 40) return;
            string ta = _textA, tb = _textB;
            bool hasA = !string.IsNullOrEmpty(ta), hasB = !string.IsNullOrEmpty(tb);
            if (!hasA && !hasB) return;

            double fs = Math.Max(14.0, Math.Min(46.0, Math.Min(w * 0.029, h * 0.085)));
            double maxW = Math.Max(60.0, w - 2.0 * Math.Max(24.0, w * 0.05));
            string sizeKey = fs.ToString("0.##", CultureInfo.InvariantCulture) + "|" + maxW.ToString("0.#", CultureInfo.InvariantCulture);

            if (hasA)
            {
                string k = sizeKey + "|" + ta;
                if (k != _keyA)
                {
                    _keyA = k;
                    _geoA = BuildLine(ta, fs, maxW, out _hA);
                }
            }
            else { _keyA = ""; _geoA = null; _hA = 0; }

            if (hasB)
            {
                string k = sizeKey + "|" + tb;
                if (k != _keyB)
                {
                    _keyB = k;
                    _geoB = BuildLine(tb, fs, maxW, out _hB);
                }
            }
            else { _keyB = ""; _geoB = null; _hB = 0; }

            double x = (w - maxW) / 2.0;
            double gap = Math.Max(4.0, fs * 0.22);
            double y = h - _bottomPad;
            // 第 1 组在最下，第 2 组叠在其上方
            if (_geoA != null)
            {
                y -= _hA;
                DrawShadowed(dc, _geoA, fs, x, y);
                y -= gap;
            }
            if (_geoB != null)
            {
                y -= _hB;
                DrawShadowed(dc, _geoB, fs, x, y);
            }
        }
    }
}