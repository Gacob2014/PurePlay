// PurePlay - 轻量媒体播放器
// 使用 Windows 自带的 .NET Framework 4.8 与 WPF MediaElement，无第三方依赖。
// 目标编译器：.NET Framework 4.x csc（C# 5 语法）。
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace PurePlay
{
    public enum MediaKind
    {
        Video,
        Audio,
        Image
    }

    public enum PlayMode
    {
        Sequential = 0, // 顺序
        Reverse = 1,    // 倒序
        RepeatOne = 2,  // 单曲循环
        Shuffle = 3     // 随机顺序
    }

    public sealed class MediaItem
    {
        public string Path;
        public string FileName;
        public MediaKind Kind;
        public string Extension;   // 大写，不含点，如 MP4
        public double Duration;    // 秒；图片为 0，播放时使用轮播间隔
        public bool DurationKnown;

        public MediaItem(string path)
        {
            Path = path;
            FileName = System.IO.Path.GetFileName(path);
            Extension = (System.IO.Path.GetExtension(path) ?? "").TrimStart('.').ToUpperInvariant();
            Kind = MediaCatalog.KindForExtension(Extension);
        }
    }

    public static class MediaCatalog
    {
        private static readonly HashSet<string> ImageExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "jpg", "jpeg", "png", "bmp", "gif", "tif", "tiff", "ico"
        };

        private static readonly HashSet<string> AudioExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "mp3", "aac", "acc", "wav", "m4a", "wma", "flac", "aiff", "aif", "mka",
            "ogg", "oga", "opus", "spx"
        };

        private static readonly HashSet<string> VideoExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "mp4", "m4v", "mov", "avi", "mpg", "mpeg", "mpe", "wmv", "asf",
            "mkv", "3gp", "3g2", "vob", "ts", "m2ts", "mts", "divx",
            "flv", "f4v", "webm", "ogv"
        };

        public static bool IsSupportedExtension(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return false;
            ext = ext.TrimStart('.');
            return ImageExt.Contains(ext) || AudioExt.Contains(ext) || VideoExt.Contains(ext);
        }

        public static MediaKind KindForExtension(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return MediaKind.Video;
            ext = ext.TrimStart('.');
            if (ImageExt.Contains(ext)) return MediaKind.Image;
            if (AudioExt.Contains(ext)) return MediaKind.Audio;
            return MediaKind.Video;
        }

        public static string KindLabel(MediaKind kind)
        {
            switch (kind)
            {
                case MediaKind.Image: return "图片";
                case MediaKind.Audio: return "音频";
                default: return "视频";
            }
        }

        // 打开文件对话框的筛选器（字符串由调用方按索引解析）
        public const string VideoPatterns =
            "*.mp4;*.m4v;*.mov;*.avi;*.mpg;*.mpeg;*.mpe;*.wmv;*.asf;*.mkv;*.3gp;*.3g2;*.vob;*.ts;*.m2ts;*.mts;*.divx;*.flv;*.f4v;*.webm;*.ogv";
        public const string AudioPatterns =
            "*.mp3;*.aac;*.acc;*.wav;*.m4a;*.wma;*.flac;*.aiff;*.aif;*.mka;*.ogg;*.oga;*.opus;*.spx";
        public const string ImagePatterns =
            "*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.ico";
        public const string AllPatterns = VideoPatterns + ";" + AudioPatterns + ";" + ImagePatterns;
    }
}

namespace PurePlay
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    public static class Native
    {
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWA_CAPTION_COLOR = 35;
        public const int DWMWCP_DONOTROUND = 1;
        public const int DWMWCP_ROUND = 2;
        public const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
        public const uint MONITOR_DEFAULTTONEAREST = 2;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll", EntryPoint = "PostMessageW")]
        private static extern bool PostMessageRaw(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        public static bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam)
        {
            try { return PostMessageRaw(hWnd, (uint)msg, wParam, lParam); } catch { return false; }
        }

        // ---- 叠加层窗口（播放控件所在的透明子层）同步用 ----
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x00000080L;
        public const long WS_EX_NOACTIVATE = 0x08000000L;
        public const int SWP_NOSIZE = 0x0001;
        public const int SWP_NOMOVE = 0x0002;
        public const int SWP_NOZORDER = 0x0004;
        public const int SWP_NOACTIVATE = 0x0010;
        public const int SWP_NOREDRAW = 0x0008;
        public const int SWP_FRAMECHANGED = 0x0020;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtrRaw(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtrRaw(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, int uFlags);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        public static bool TryGetWindowRect(IntPtr hwnd, out RECT rect)
        {
            rect = new RECT();
            try { return hwnd != IntPtr.Zero && GetWindowRect(hwnd, out rect) && rect.Width > 0 && rect.Height > 0; }
            catch { return false; }
        }

        public static bool TrySetWindowPos(IntPtr hwnd, int x, int y, int w, int h, int flags)
        {
            try { return hwnd != IntPtr.Zero && SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, flags); }
            catch { return false; }
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessageRaw(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        // 交给系统移动循环拖动窗口（与拖动标题栏同效：带贴边吸附、跨屏 DPI 处理）
        public static void BeginSystemMove(IntPtr hwnd)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return;
                POINT cp;
                if (!GetCursorPos(out cp)) return;
                int lp = ((cp.Y & 0xFFFF) << 16) | (cp.X & 0xFFFF);
                SendMessageRaw(hwnd, 0x00A1 /* WM_NCLBUTTONDOWN */, new IntPtr(2 /* HTCAPTION */), new IntPtr(lp));
            }
            catch { }
        }

        // 交给系统缩放循环（按命中的边缘 HTLEFT / HTRIGHT / HTTOP ... 调整窗口大小）
        public static void BeginSystemResize(IntPtr hwnd, int hitTestCode)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return;
                POINT cp;
                if (!GetCursorPos(out cp)) return;
                int lp = ((cp.Y & 0xFFFF) << 16) | (cp.X & 0xFFFF);
                SendMessageRaw(hwnd, 0x00A1 /* WM_NCLBUTTONDOWN */, new IntPtr(hitTestCode), new IntPtr(lp));
            }
            catch { }
        }

        public static bool IsHwndVisible(IntPtr hwnd)
        {
            try { return hwnd != IntPtr.Zero && IsWindowVisible(hwnd); }
            catch { return false; }
        }

        public static bool IsIconicSafe(IntPtr hwnd)
        {
            try { return hwnd != IntPtr.Zero && IsIconic(hwnd); }
            catch { return false; }
        }

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        // 参数必须按 IDropTarget 接口类型封送（传 CCW 的 IDropTarget 接口指针）；写成 object + MarshalAs(Interface) 时 OLE 找不到目标
        [DllImport("ole32.dll")]
        public static extern int RegisterDragDrop(IntPtr hwnd, IDropTarget dropTarget);

        [DllImport("ole32.dll")]
        public static extern int RevokeDragDrop(IntPtr hwnd);

        public static void AddWindowExStyle(IntPtr hwnd, long bits)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return;
                long cur = GetWindowLongPtrRaw(hwnd, GWL_EXSTYLE).ToInt64();
                SetWindowLongPtrRaw(hwnd, GWL_EXSTYLE, new IntPtr(cur | bits));
            }
            catch { }
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int StrCmpLogicalW(string x, string y);

        public static void SetDwmInt(IntPtr hwnd, int attr, int value)
        {
            try
            {
                int v = value;
                DwmSetWindowAttribute(hwnd, attr, ref v, 4);
            }
            catch { }
        }

        public static void ApplyWindowChromeLook(IntPtr hwnd, bool dark, bool rounded)
        {
            SetDwmInt(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, dark ? 1 : 0);
            // 普通状态使用 Windows 系统原生圆角（Windows 11 为 8 DIP）：由 DWM 同时完成窗口圆角裁剪与贴合的投影，
            // 不再用窗口区域裁剪；最大化 / 全屏时保持直角。Windows 10 不支持该属性，窗口保持直角。
            SetDwmInt(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, rounded ? DWMWCP_ROUND : DWMWCP_DONOTROUND);
            SetDwmInt(hwnd, DWMWA_BORDER_COLOR, DWMWA_COLOR_NONE);
            SetDwmInt(hwnd, DWMWA_CAPTION_COLOR, 0x0012100E); // 深色标题栏（COLORREF: BBGGRR）
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int cxLeftWidth, cxRightWidth, cyTopHeight, cyBottomHeight;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

        /// <summary>启用 / 关闭 Windows 系统（DWM）窗口投影：由桌面窗口管理器合成绘制，不占用程序自身渲染资源。
        /// 通过把 1 像素不可见玻璃边框延伸进客户区激活 DWM 阴影；最大化 / 全屏时关闭（无需投影，也避免贴边 1px 边框）。</summary>
        public static void SetSystemShadow(IntPtr hwnd, bool enabled)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return;
                MARGINS m = new MARGINS();
                if (enabled) { m.cxLeftWidth = 1; m.cxRightWidth = 1; m.cyTopHeight = 1; m.cyBottomHeight = 1; }
                DwmExtendFrameIntoClientArea(hwnd, ref m);
            }
            catch { }
        }

        public static bool TryGetCursorPos(out POINT p)
        {
            return GetCursorPos(out p);
        }

        public static bool TryGetMonitorRect(IntPtr hwnd, bool workArea, out RECT rect)
        {
            rect = new RECT();
            try
            {
                IntPtr hmon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                if (hmon == IntPtr.Zero) return false;
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(hmon, ref mi)) return false;
                rect = workArea ? mi.rcWork : mi.rcMonitor;
                return true;
            }
            catch { return false; }
        }

        public sealed class NaturalComparer : IComparer<string>
        {
            public int Compare(string x, string y)
            {
                if (ReferenceEquals(x, y)) return 0;
                if (x == null) return -1;
                if (y == null) return 1;
                try { return StrCmpLogicalW(x, y); }
                catch { return string.Compare(x, y, StringComparison.CurrentCultureIgnoreCase); }
            }
        }
    }

    // 仅当环境变量 PUREPLAY_TEST_LOG 指向一个文件时才写入诊断日志，正常使用零开销。
    public static class Diag
    {
        private static readonly object Sync = new object();
        private static System.IO.StreamWriter _writer;
        private static bool _inited;

        private static void EnsureInit()
        {
            if (_inited) return;
            _inited = true;
            try
            {
                string path = Environment.GetEnvironmentVariable("PUREPLAY_TEST_LOG");
                if (!string.IsNullOrEmpty(path))
                {
                    string dir = System.IO.Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
                    _writer = new System.IO.StreamWriter(path, false, new UTF8Encoding(false));
                    _writer.AutoFlush = true;
                }
            }
            catch { _writer = null; }
        }

        public static bool Enabled
        {
            get { EnsureInit(); return _writer != null; }
        }

        public static void Log(string format, params object[] args)
        {
            EnsureInit();
            if (_writer == null) return;
            lock (Sync)
            {
                try
                {
                    string msg = args != null && args.Length > 0 ? string.Format(format, args) : format;
                    _writer.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg);
                }
                catch { }
            }
        }
    }
}