using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PurePlay
{
    /// <summary>播放顺序计算：纯逻辑，方便单元测试与维护。</summary>
    public static class PlaybackNavigator
    {
        public static int NextIndex(int count, int current, PlayMode mode, bool naturalEnd, Random rng, List<int> shuffleHistory)
        {
            if (count <= 0) return -1;
            if (count == 1) return 0;
            if (current < 0 || current >= count) current = mode == PlayMode.Reverse ? count - 1 : 0;

            switch (mode)
            {
                case PlayMode.Reverse:
                    return (current - 1 + count) % count;
                case PlayMode.RepeatOne:
                    return naturalEnd ? current : (current + 1) % count;
                case PlayMode.Shuffle:
                    return ShuffleNext(count, current, rng, shuffleHistory);
                default:
                    return (current + 1) % count;
            }
        }

        public static int PrevIndex(int count, int current, PlayMode mode, Random rng, List<int> shuffleHistory)
        {
            if (count <= 0) return -1;
            if (count == 1) return 0;
            if (current < 0 || current >= count) current = 0;

            switch (mode)
            {
                case PlayMode.Reverse:
                    return (current + 1) % count;
                case PlayMode.RepeatOne:
                    return (current - 1 + count) % count;
                case PlayMode.Shuffle:
                    return ShufflePrev(count, current, rng, shuffleHistory);
                default:
                    return (current - 1 + count) % count;
            }
        }

        private static int ShuffleNext(int count, int current, Random rng, List<int> history)
        {
            if (history == null) return PickRandomDifferent(count, current, -1, rng);
            // 记录来路，便于“上一首”按随机历史回退
            if (history.Count == 0 || history[history.Count - 1] != current)
                history.Add(current);
            if (history.Count > 256) history.RemoveRange(0, history.Count - 128);

            int avoid = -1;
            if (count > 2 && history.Count >= 2)
            {
                // 尽量避免立刻回到刚刚播放过的那一项，随机感更自然
                avoid = history[history.Count - 2];
            }
            return PickRandomDifferent(count, current, avoid, rng);
        }

        private static int ShufflePrev(int count, int current, Random rng, List<int> history)
        {
            if (history != null && history.Count > 0)
            {
                int idx = history[history.Count - 1];
                history.RemoveAt(history.Count - 1);
                if (idx >= 0 && idx < count && idx != current) return idx;
            }
            return PickRandomDifferent(count, current, -1, rng);
        }

        private static int PickRandomDifferent(int count, int current, int alsoAvoid, Random rng)
        {
            if (rng == null) rng = new Random();
            for (int i = 0; i < 24; i++)
            {
                int r = rng.Next(count);
                if (r == current) continue;
                if (alsoAvoid >= 0 && r == alsoAvoid && count > 2) continue;
                return r;
            }
            // 确定性回退
            if (alsoAvoid >= 0 && alsoAvoid != current && count > 2) return alsoAvoid;
            return (current + 1) % count;
        }
    }

    public static class FormatUtil
    {
        public static string Time(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
            long total = (long)Math.Floor(seconds + 0.0001);
            long h = total / 3600;
            long m = (total % 3600) / 60;
            long s = total % 60;
            if (h > 0) return string.Format("{0}:{1:00}:{2:00}", h, m, s);
            return string.Format("{0:00}:{1:00}", m, s);
        }

        public static string ShortTime(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
            long total = (long)Math.Round(seconds);
            if (total >= 3600)
            {
                long h = total / 3600;
                long m = (total % 3600) / 60;
                return string.Format("{0} 小时 {1} 分", h, m);
            }
            if (total >= 60)
            {
                long m = total / 60;
                long s = total % 60;
                return s == 0 ? string.Format("{0} 分钟", m) : string.Format("{0} 分 {1} 秒", m, s);
            }
            return string.Format("{0} 秒", total);
        }

        public static string Trimmed(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (text.Length <= maxChars) return text;
            return text.Substring(0, Math.Max(0, maxChars - 1)) + "…";
        }
    }

    /// <summary>用户偏好：音量、图片间隔、播放顺序、窗口尺寸等，保存在 %APPDATA%\PurePlay\settings.ini。</summary>
    public sealed class AppSettings
    {
        public int Volume = 80;
        public int SlideshowSeconds = 5;
        public PlayMode Mode = PlayMode.Sequential;
        public bool PlaylistOpen = false;
        public bool SubOn = true;
        public double Width = 1280;
        public double Height = 720;
        public double Left = double.NaN;
        public double Top = double.NaN;

        public static string ConfigPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PurePlay");
                return Path.Combine(dir, "settings.ini");
            }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (!File.Exists(ConfigPath)) return s;
                foreach (string raw in File.ReadAllLines(ConfigPath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    int iv;
                    double dv;
                    switch (key)
                    {
                        case "volume":
                            if (int.TryParse(val, out iv)) s.Volume = Math.Max(0, Math.Min(100, iv));
                            break;
                        case "slideshow":
                            if (int.TryParse(val, out iv)) s.SlideshowSeconds = Math.Max(1, Math.Min(120, iv));
                            break;
                        case "mode":
                            if (int.TryParse(val, out iv) && iv >= 0 && iv <= 3) s.Mode = (PlayMode)iv;
                            break;
                        case "playlist_open":
                            s.PlaylistOpen = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                            break;
                        case "sub_on":
                            s.SubOn = !(val == "0" || val.Equals("false", StringComparison.OrdinalIgnoreCase));
                            break;
                        case "width":
                            if (double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dv)) s.Width = Math.Max(860, Math.Min(4000, dv));
                            break;
                        case "height":
                            if (double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dv)) s.Height = Math.Max(540, Math.Min(3000, dv));
                            break;
                        case "left":
                            if (double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dv)) s.Left = dv;
                            break;
                        case "top":
                            if (double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dv)) s.Top = dv;
                            break;
                    }
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(ConfigPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# PurePlay settings");
                sb.AppendLine("volume=" + Volume);
                sb.AppendLine("slideshow=" + SlideshowSeconds);
                sb.AppendLine("mode=" + ((int)Mode));
                sb.AppendLine("playlist_open=" + (PlaylistOpen ? "1" : "0"));
                sb.AppendLine("sub_on=" + (SubOn ? "1" : "0"));
                sb.AppendLine("width=" + Width.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("height=" + Height.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                if (!double.IsNaN(Left) && !double.IsNaN(Top))
                {
                    sb.AppendLine("left=" + Left.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                    sb.AppendLine("top=" + Top.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                }
                File.WriteAllText(ConfigPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }
}