using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PurePlay
{
    public sealed class PlayerWindow : Window
    {
        private const double PlaylistW = 320;
        private const double StageReserve = 330;
        private const double AutoHideMs = 2000;

        private readonly AppSettings _settings;
        private readonly Random _rng = new Random();
        private readonly List<MediaItem> _items = new List<MediaItem>();
        private readonly List<int> _shuffleHistory = new List<int>();
        private readonly string[] _pendingArgs;

        private PlayMode _mode;
        private int _volume;
        private int _volumeBeforeMute;
        private int _slideshowSeconds;
        private bool _muted;

        private int _currentIndex = -1;
        private int _loadToken;
        private int _endedToken = -1;
        private int _consecutiveFailures;
        private bool _isPlaying;
        private bool _wasPlayingIntent;
        private bool _mediaReady;
        private bool _isLoadingMedia;
        private bool _isImage;
        private bool _audioModeActive;
        private bool _errorShown;
        private bool _suppressMediaEvents;
        private bool _seeking;
        private double _pendingSeekRatio;
        private double _imageElapsed;
        private double _imageDuration;
        private double _mediaDuration;
        private double _lastKnownPos;
        private double _phase;
        private double _lastTickMs;
        private int _wheelAcc;

        private bool _playlistRequested;
        private bool _chromeVisible = true;
        private bool _isFullscreen;
        private bool _isMaximized;
        private bool _wasMaximizedBeforeFullscreen;
        private double _restoreLeft, _restoreTop, _restoreWidth, _restoreHeight;
        private double _normalLeft, _normalTop, _normalWidth = 1280, _normalHeight = 720;

        private bool _windowDragging;
        private bool _dragOver;
        private long _hideCursorX, _hideCursorY;
        private long _lastActivityMs;

        private int _hudSeq;
        private long _loadStartMs;
        private string _audioInfoKey = "";
        private DispatcherTimer _failTimer;

        private IntPtr _hwnd;
        private WindowChrome _wc;

        // UI 元素
        private Grid _root;
        private Grid _stage;

        // 播放引擎（libmpv：画面由 mpv 渲染到本窗口内的子窗口，控件位于其上的透明叠加层）
        private MpvEngine _mpv;
        private bool _mpvReady;
        private string _mpvLastLog = "";

        // 叠加层窗口：承载全部 WPF 控件（视频子窗口是原生 HWND，WPF 内容必须画在它上方的独立分层窗口里）
        private Window _overlay;
        private IntPtr _overlayHwnd;
        private bool _overlayShown;

        // 画面宽高比：_contentAspect>0 表示当前项有固定画面比例（视频/图片）
        private double _contentAspect;
        private double _lockAspect;
        private int _contentPxW, _contentPxH;
        private bool _suppressAutoFit;
        private Image _imageView;
        private AudioStage _audioStage;
        private DropStageView _dropStage;
        private DropOverlayView _dropOverlay;
        private Border _errorPanel;
        private TextBlock _errorFileText;
        private TextBlock _errorDetailText;
        private Grid _chrome;
        private Border _topBar;
        private Border _bottomBar;
        private Grid _ctrlRow;
        private Border _playlistPanel;
        private TextBlock _titleText;
        private Border _indexChip;
        private TextBlock _indexChipText;
        private Border _formatChip;
        private TextBlock _formatChipText;
        private IconButton _minBtn, _maxBtn, _closeBtn;
        private SeekBar _seekBar;
        private TextBlock _curTime, _totalTime;
        private IconButton _prevBtn, _backBtn, _playBtn, _fwdBtn, _nextBtn;
        private IconButton _volumeBtn;
        private VolumeBar _volumeBar;
        private TextBlock _volumePct;
        private IconButton _intervalMinus, _intervalPlus;
        private TextBlock _intervalLabel;
        private IconButton _playlistBtn, _fullscreenBtn, _infoBtn;
        private TextBlock _playlistCountText;
        private PlaylistView _playlistView;

        // 文件详情面板（悬浮卡片）与画面区右键菜单
        private bool _infoPanelOpen;
        private Border _infoPanel;
        private TextBlock _infoName, _infoPath;
        private StackPanel _infoRows;
        private ContextMenu _contextMenu;
        private bool _contextMenuOpen;
        private readonly List<ModeButton> _modeButtons = new List<ModeButton>();
        private Border _hud;
        private System.Windows.Shapes.Ellipse _hudDot;
        private TextBlock _hudText;
        private DispatcherTimer _timer;
        private DispatcherTimer _hudTimer;

        // 字幕：最多两组（第 1 组在下、第 2 组在上），与视频同名自动载入，可手动开关 / 载入 / 清除
        private SubtitleTrack _subA, _subB;
        private bool _subEnabled = true;
        private bool _subPanelOpen;
        private SubtitleView _subView;
        private Border _subPanel;
        private IconButton _subBtn;
        private PillButton _subToggleBtn;
        private TextBlock _subName1, _subName2;
        private bool _suppressPauseChrome;

        // 音轨（多语言配音）：默认跟随文件内置默认音轨（aid=auto），可手动切换
        private bool _audioPanelOpen;
        private Border _audioPanel;
        private IconButton _audioBtn;
        private StackPanel _audioListPanel;
        private readonly List<MpvEngine.AudioTrack> _audioTracks = new List<MpvEngine.AudioTrack>();
        private int _audioTrackChoice = -1;      // -1 = 自动（文件默认）

        // 视频缩放：窗口比例与视频比例有极小偏差时轻微放大铺满，消除边缘 1 像素黑线
        private double _videoZoomApplied = double.NaN;

        public PlayerWindow(AppSettings settings, string[] args)
        {
            _settings = settings ?? new AppSettings();
            _pendingArgs = args ?? new string[0];
            _mode = _settings.Mode;
            _volume = Math.Max(0, Math.Min(100, _settings.Volume));
            _volumeBeforeMute = _volume > 0 ? _volume : 80;
            _slideshowSeconds = Math.Max(1, Math.Min(120, _settings.SlideshowSeconds));
            _playlistRequested = _settings.PlaylistOpen;
            _subEnabled = _settings.SubOn;

            InitWindowProperties();
            InitWindowPlacement();
            BuildUi();
            InitTimers();
            WireWindowEvents();
        }

        private void InitMpv()
        {
            _mpv = new MpvEngine();
            _mpv.FileLoaded += OnMpvFileLoaded;
            _mpv.EndFile += OnMpvEndFile;
            _mpv.LogMessage += OnMpvLog;
            bool ok = _mpv.Initialize(_volume, _hwnd);
            _mpvReady = ok;
            Diag.Log("MPV_INIT ok={0} err=\"{1}\" wid={2} engine=\"{3}\"", ok ? 1 : 0, ok ? "" : (MpvEngine.LoadError ?? ""), _hwnd, EngineLoader.EnginePath ?? "");
        }

        private static long NowMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private MediaItem CurrentItem
        {
            get
            {
                if (_currentIndex < 0 || _currentIndex >= _items.Count) return null;
                return _items[_currentIndex];
            }
        }

        // ============================ 窗口初始化 ============================

        private void InitWindowProperties()
        {
            Title = "PurePlay";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ShowInTaskbar = true;
            Background = new SolidColorBrush(Color.FromRgb(5, 6, 8));
            FontFamily = Ui.FontFamily;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            MinWidth = 360;
            MinHeight = 240;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            _wc = new WindowChrome();
            _wc.CaptionHeight = 0;
            _wc.ResizeBorderThickness = new Thickness(6);
            _wc.GlassFrameThickness = new Thickness(0);
            // 圆角与投影均交给 DWM 系统原生效果；不设置 WindowChrome.CornerRadius，避免它再按固定半径重设窗口区域
            _wc.UseAeroCaptionButtons = false;
            WindowChrome.SetWindowChrome(this, _wc);
        }

        private const double DefaultWidth = 1280;
        private const double DefaultHeight = 720;

        private void InitWindowPlacement()
        {
            // 无文件启动（空窗口）时每次固定以 16:9 默认尺寸打开；带文件启动时沿用上次窗口尺寸，随后按画面比例适配
            bool emptyStart = _pendingArgs == null || _pendingArgs.Length == 0;
            double w = emptyStart ? DefaultWidth : Math.Max(MinWidth, _settings.Width);
            double h = emptyStart ? DefaultHeight : Math.Max(MinHeight, _settings.Height);

            // 限制在屏幕范围内（空窗口按 16:9 等比缩小）
            double vL = SystemParameters.VirtualScreenLeft;
            double vT = SystemParameters.VirtualScreenTop;
            double vW = SystemParameters.VirtualScreenWidth;
            double vH = SystemParameters.VirtualScreenHeight;
            if (vW > 0 && vH > 0 && (w > vW || h > vH))
            {
                double k = Math.Min(vW / w, vH / h);
                w = Math.Floor(w * k);
                h = emptyStart ? Math.Floor(w * DefaultHeight / DefaultWidth) : Math.Floor(h * k);
            }

            double left, top;
            bool savedOk = !double.IsNaN(_settings.Left) && !double.IsNaN(_settings.Top) &&
                           _settings.Left + w > vL + 120 && _settings.Left < vL + vW - 120 &&
                           _settings.Top + h > vT + 80 && _settings.Top < vT + vH - 80;
            if (savedOk)
            {
                left = _settings.Left;
                top = _settings.Top;
            }
            else
            {
                Rect wa = SystemParameters.WorkArea;
                left = wa.Left + (wa.Width - w) / 2;
                top = wa.Top + (wa.Height - h) / 2;
            }
            Left = left; Top = top; Width = w; Height = h;
            _normalLeft = left; _normalTop = top; _normalWidth = w; _normalHeight = h;
        }

        private void InitTimers()
        {
            _timer = new DispatcherTimer(DispatcherPriority.Render);
            _timer.Interval = TimeSpan.FromMilliseconds(50);
            _timer.Tick += OnTick;
            _lastTickMs = (double)NowMs();

            _hudTimer = new DispatcherTimer();
            _hudTimer.Tick += OnHudTimerTick;

            _failTimer = new DispatcherTimer();
            _failTimer.Tick += OnFailTimerTick;
        }

        private void WireWindowEvents()
        {
            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closing += OnClosing;
            Activated += OnActivated;
            Deactivated += OnDeactivated;
            PreviewKeyDown += OnPreviewKeyDown;
            SizeChanged += OnWindowSizeChanged;
            StateChanged += OnWindowStateChanged;
            LocationChanged += OnWindowLocationChanged;

            // 鼠标、拖放等交互全部发生在叠加层的根元素上（覆盖整个窗口）
            _root.AllowDrop = true;
            _root.PreviewMouseMove += OnPreviewMouseMove;
            _root.PreviewMouseDown += OnPreviewMouseDown;
            _root.PreviewMouseRightButtonUp += OnPreviewMouseRightButtonUp;
            _root.PreviewMouseLeftButtonUp += OnPreviewMouseLeftButtonUp;
            _root.LostMouseCapture += OnLostMouseCapture;
            _root.PreviewMouseWheel += OnPreviewMouseWheel;
            _root.DragEnter += OnDragEnter;
            _root.DragOver += OnDragOver;
            _root.DragLeave += OnDragLeave;
            _root.Drop += OnDrop;
            _root.SizeChanged += OnRootSizeChanged;
        }

        // ---------- 叠加层窗口 ----------

        private void ShowOverlay()
        {
            if (_overlay != null) return;
            _overlay = new Window();
            _overlay.Title = "PurePlay Overlay";
            _overlay.WindowStyle = WindowStyle.None;
            _overlay.AllowsTransparency = true;
            _overlay.Background = Brushes.Transparent;
            _overlay.ResizeMode = ResizeMode.NoResize;
            _overlay.ShowInTaskbar = false;
            _overlay.ShowActivated = false;
            _overlay.Focusable = false;
            _overlay.WindowStartupLocation = WindowStartupLocation.Manual;
            _overlay.UseLayoutRounding = true;
            _overlay.FontFamily = Ui.FontFamily;
            _overlay.Topmost = false;
            RECT wr0;
            if (Native.TryGetWindowRect(_hwnd, out wr0))
            {
                _overlay.Left = wr0.Left; _overlay.Top = wr0.Top;
                _overlay.Width = Math.Max(1, wr0.Width); _overlay.Height = Math.Max(1, wr0.Height);
            }
            _overlay.Owner = this;
            _overlay.Content = _root;
            _overlay.Show();
            _overlayShown = true;
            try
            {
                _overlayHwnd = new WindowInteropHelper(_overlay).Handle;
                Native.AddWindowExStyle(_overlayHwnd, Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
                // 在该分层窗口上注册原生 OLE 放置目标，接收“拖文件到窗口打开”
                try
                {
                    _oleTarget = new OleDropTarget(OnOleDragEnter, OnOleDragLeave, OnOleDragOver, OnOleDrop);
                    Native.RevokeDragDrop(_overlayHwnd);
                    int hrDrop = Native.RegisterDragDrop(_overlayHwnd, _oleTarget);
                    Diag.Log("OLEDROP hwnd={0} hr=0x{1:X8}", _overlayHwnd, hrDrop);
                }
                catch (Exception ex) { Diag.Log("OLEDROP_ERR {0}", ex.Message); }
            }
            catch { _overlayHwnd = IntPtr.Zero; }
            SyncOverlayBounds();
            UpdateRootClip();
            Diag.Log("OVERLAY shown hwnd={0}", _overlayHwnd);
        }

        private void SyncOverlayBounds()
        {
            if (!_overlayShown || _overlayHwnd == IntPtr.Zero || _hwnd == IntPtr.Zero) return;
            try
            {
                // 不能用 WPF 的 WindowState 判断：系统缩放/还原时 WM_WINDOWPOSCHANGED 先于 WPF 更新 WindowState 到达
                if (Native.IsIconicSafe(_hwnd)) return;
                RECT wr;
                if (!Native.TryGetWindowRect(_hwnd, out wr)) return;
                if (wr.Width < 8 || wr.Height < 8 || wr.Left <= -30000 || wr.Top <= -30000) return;
                RECT cur;
                if (Native.TryGetWindowRect(_overlayHwnd, out cur) &&
                    cur.Left == wr.Left && cur.Top == wr.Top && cur.Width == wr.Width && cur.Height == wr.Height) return;
                Native.TrySetWindowPos(_overlayHwnd, wr.Left, wr.Top, wr.Width, wr.Height,
                    Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            }
            catch { }
        }

        // Windows 11 系统窗口圆角半径固定为 8 DIP：主窗口由 DWM 原生圆角裁剪并生成贴合的投影，
        // 叠加层按同一半径裁剪，保证控件层与窗口轮廓完全对齐
        private const double SystemCornerRadius = 8.0;

        // 叠加层内容按窗口圆角裁剪（普通状态圆角、最大化/全屏直角）
        private void UpdateRootClip()
        {
            try
            {
                double w = _root.ActualWidth, h = _root.ActualHeight;
                if (w <= 0 || h <= 0) return;
                double r = (!_isFullscreen && !_isMaximized) ? SystemCornerRadius : 0;
                _root.Clip = new RectangleGeometry(new Rect(0, 0, w, h), r, r);
            }
            catch { }
        }

        private void OnRootSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateRootClip();
            UpdateCtrlRowWidth();
        }

        // 视频播放时隐藏舞台（露出 mpv 的视频子窗口），其余状态显示舞台
        private void RefreshStageMode()
        {
            bool video = _items.Count > 0 && _mediaReady && !_isImage && !_audioModeActive && !_errorShown;
            Visibility v = video ? Visibility.Collapsed : Visibility.Visible;
            if (_stage.Visibility != v) _stage.Visibility = v;
            UpdateTransportHints();
        }

        // 传送按钮悬停提示：图片模式下 ←/→ 对应上一张/下一张
        private void UpdateTransportHints()
        {
            if (_backBtn == null || _fwdBtn == null) return;
            bool img = _isImage && _items.Count > 0;
            _backBtn.ToolTip = img ? "上一张 (←)" : "后退 15 秒 (←)";
            _fwdBtn.ToolTip = img ? "下一张 (→)" : "前进 15 秒 (→)";
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Native.ApplyWindowChromeLook(_hwnd, true, !_isFullscreen && !_isMaximized);
            Native.SetSystemShadow(_hwnd, !_isFullscreen && !_isMaximized);
            try
            {
                HwndSource src = HwndSource.FromHwnd(_hwnd);
                if (src != null) src.AddHook(WndProc);
            }
            catch { }
        }

        // 窗口消息：WM_SIZING 时按画面宽高比锁定缩放
        private const int WM_SIZING = 0x0214;
        private const int WM_WINDOWPOSCHANGED = 0x0047;
        private const int WM_SHOWWINDOW = 0x0018;
        private const int WMSZ_LEFT = 1, WMSZ_RIGHT = 2, WMSZ_TOP = 3, WMSZ_TOPLEFT = 4, WMSZ_TOPRIGHT = 5, WMSZ_BOTTOM = 6, WMSZ_BOTTOMLEFT = 7, WMSZ_BOTTOMRIGHT = 8;

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_WINDOWPOSCHANGED || msg == 0x0005 /* WM_SIZE */)
            {
                try { SyncOverlayBounds(); } catch { }
            }
            if (msg == WM_SHOWWINDOW)
            {
                try { SyncOverlayBounds(); } catch { }
            }
            if (msg == WM_SIZING && _lockAspect > 0.01 && !_isFullscreen && !_isMaximized && lParam != IntPtr.Zero)
            {
                try
                {
                    RECT r = (RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(RECT));
                    int edge = wParam.ToInt32();
                    double aspect = _lockAspect;
                    double sx = DpiX(), sy = DpiY();
                    if (sx <= 0.1) sx = 1.0;
                    if (sy <= 0.1) sy = 1.0;
                    int minW = (int)Math.Round(360 * sx), minH = (int)Math.Round(240 * sy);
                    int w = r.Width, h = r.Height;
                    bool widthDriven;
                    switch (edge)
                    {
                        case WMSZ_LEFT:
                        case WMSZ_RIGHT:
                            widthDriven = true;
                            break;
                        case WMSZ_TOP:
                        case WMSZ_BOTTOM:
                            widthDriven = false;
                            break;
                        default:
                            widthDriven = true; // 四角：与拖动方向同边的那条边为主
                            break;
                    }
                    if (widthDriven)
                    {
                        if (w < minW) w = minW;
                        h = (int)Math.Round(w / aspect);
                        // 高度也需满足最小高度，同时不超过屏幕工作区
                        if (h < minH) { h = minH; w = (int)Math.Round(h * aspect); }
                    }
                    else
                    {
                        if (h < minH) h = minH;
                        w = (int)Math.Round(h * aspect);
                        if (w < minW) { w = minW; h = (int)Math.Round(w / aspect); }
                    }
                    switch (edge)
                    {
                        case WMSZ_LEFT:
                            r.Left = r.Right - w;
                            { int cy = (r.Top + r.Bottom) / 2; r.Top = cy - h / 2; }
                            r.Bottom = r.Top + h;
                            break;
                        case WMSZ_RIGHT:
                            r.Right = r.Left + w;
                            { int cy = (r.Top + r.Bottom) / 2; r.Top = cy - h / 2; }
                            r.Bottom = r.Top + h;
                            break;
                        case WMSZ_TOP:
                            r.Top = r.Bottom - h;
                            { int cx = (r.Left + r.Right) / 2; r.Left = cx - w / 2; }
                            r.Right = r.Left + w;
                            break;
                        case WMSZ_BOTTOM:
                            r.Bottom = r.Top + h;
                            { int cx = (r.Left + r.Right) / 2; r.Left = cx - w / 2; }
                            r.Right = r.Left + w;
                            break;
                        case WMSZ_TOPLEFT:      // 锚定右下
                            r.Left = r.Right - w;
                            r.Top = r.Bottom - h;
                            break;
                        case WMSZ_TOPRIGHT:     // 锚定左下
                            r.Right = r.Left + w;
                            r.Top = r.Bottom - h;
                            break;
                        case WMSZ_BOTTOMLEFT:   // 锚定右上
                            r.Left = r.Right - w;
                            r.Bottom = r.Top + h;
                            break;
                        case WMSZ_BOTTOMRIGHT:  // 锚定左上
                            r.Right = r.Left + w;
                            r.Bottom = r.Top + h;
                            break;
                    }
                    System.Runtime.InteropServices.Marshal.StructureToPtr(r, lParam, false);
                    handled = true;
                }
                catch { }
            }
            return IntPtr.Zero;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_hwnd == IntPtr.Zero)
                {
                    _hwnd = new WindowInteropHelper(this).Handle;
                    if (_hwnd != IntPtr.Zero)
                    {
                        bool rounded = !_isFullscreen && !_isMaximized;
                        Native.ApplyWindowChromeLook(_hwnd, true, rounded);
                        Native.SetSystemShadow(_hwnd, rounded);
                    }
                }
            }
            catch { }
            _lastActivityMs = NowMs();
            _timer.Start();
            try { ShowOverlay(); } catch (Exception ex) { Diag.Log("OVERLAY_ERR {0}", ex.Message); }
            InitMpv();
            try
            {
                DpiScale d = VisualTreeHelper.GetDpi(this);
                Diag.Log("APP_READY hwnd={0} left={1:0.0} top={2:0.0} width={3:0.0} height={4:0.0} dpi={5:0.###} fullscreen={6} max={7}",
                    _hwnd, Left, Top, ActualWidth, ActualHeight, d.DpiScaleX, _isFullscreen ? 1 : 0, _isMaximized ? 1 : 0);
            }
            catch { }

            if (_pendingArgs != null && _pendingArgs.Length > 0)
            {
                List<string> argList = new List<string>(_pendingArgs);
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    IngestFiles(argList, false);
                }));
            }
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            try { SaveSettings(); } catch { }
            try
            {
                _timer.Stop();
                _hudTimer.Stop();
                _failTimer.Stop();
                _suppressMediaEvents = true;
                if (_mpv != null)
                {
                    try { _mpv.Dispose(); } catch { }
                    _mpv = null;
                    _mpvReady = false;
                }
                if (_overlay != null)
                {
                    try { if (_overlayHwnd != IntPtr.Zero) Native.RevokeDragDrop(_overlayHwnd); } catch { }
                    _oleTarget = null;
                    try { _overlay.Close(); } catch { }
                    _overlay = null;
                    _overlayShown = false;
                }
            }
            catch { }
            Mouse.OverrideCursor = null;
            Diag.Log("CLOSE");
        }

        private void OnActivated(object sender, EventArgs e)
        {
            _lastActivityMs = NowMs();
            if (_chromeVisible) Mouse.OverrideCursor = null;
        }

        private void OnDeactivated(object sender, EventArgs e)
        {
            // 避免应用失焦后系统光标仍被隐藏
            Mouse.OverrideCursor = null;
        }

        private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateVideoZoom();
        }

        private bool _wasMinimized;
        private bool _pendingMinRestore;
        private double _preMinLeft, _preMinTop, _preMinWidth, _preMinHeight;

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            // 最小化恢复/最大化切换后，叠加层可能被系统（拥有者窗口隐藏/显示）挪走，延迟到消息处理完再同步一次
            try
            {
                if (WindowState == WindowState.Minimized)
                {
                    if (!_wasMinimized && !_isFullscreen && _hwnd != IntPtr.Zero)
                    {
                        RECT wr;
                        if (Native.TryGetWindowRect(_hwnd, out wr) && wr.Width > 8 && wr.Height > 8 && wr.Left > -30000)
                        {
                            double sx = DpiX(), sy = DpiY();
                            _wasMinimized = true;
                            _preMinLeft = wr.Left / sx; _preMinTop = wr.Top / sy;
                            _preMinWidth = wr.Width / sx; _preMinHeight = wr.Height / sy;
                        }
                    }
                }
                else if (_wasMinimized)
                {
                    // WPF 记录的最小化前位置在系统缩放后可能过期，这里按最小化前记录的实际位置精确还原
                    _wasMinimized = false;
                    if (!_isFullscreen && !_isMaximized && _preMinWidth > 100)
                    {
                        _pendingMinRestore = true;
                        Left = _preMinLeft; Top = _preMinTop;
                        Width = _preMinWidth; Height = _preMinHeight;
                        try { Native.TrySetWindowPos(_hwnd, (int)Math.Round(_preMinLeft * DpiX()), (int)Math.Round(_preMinTop * DpiY()), (int)Math.Round(_preMinWidth * DpiX()), (int)Math.Round(_preMinHeight * DpiY()), Native.SWP_NOZORDER | Native.SWP_NOACTIVATE); } catch { }
                    }
                }
            }
            catch { }
            try { SyncOverlayBounds(); } catch { }
            try
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    try
                    {
                        if (_pendingMinRestore)
                        {
                            _pendingMinRestore = false;
                            if (!_isFullscreen && !_isMaximized && _hwnd != IntPtr.Zero && _preMinWidth > 100)
                            {
                                RECT wr;
                                if (Native.TryGetWindowRect(_hwnd, out wr))
                                {
                                    double sx = DpiX(), sy = DpiY();
                                    int wl = (int)Math.Round(_preMinLeft * sx), wt = (int)Math.Round(_preMinTop * sy);
                                    int ww = (int)Math.Round(_preMinWidth * sx), wh = (int)Math.Round(_preMinHeight * sy);
                                    if (wr.Left != wl || wr.Top != wt || wr.Width != ww || wr.Height != wh)
                                        Native.TrySetWindowPos(_hwnd, wl, wt, ww, wh, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                                }
                            }
                        }
                    }
                    catch { }
                    try { SyncOverlayBounds(); } catch { }
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            catch { }
        }

        private void OnWindowLocationChanged(object sender, EventArgs e)
        {
            try { SyncOverlayBounds(); } catch { }
        }

        // 窗口比例与视频比例仅相差极小（窗口边取整 / DPI 缩放）时，mpv 按整像素适配会在两侧或上下留出 1 像素宽的背景黑线。
        // 此时用 video-zoom 把画面轻微放大到刚好铺满窗口（附带 0.08% 余量压掉取整误差）；比例差异明显（如全屏信箱）则保持 zoom=0 保留黑边。
        private void UpdateVideoZoom()
        {
            double z = 0;
            try
            {
                if (_mpv != null && _mpvReady && _mediaReady && !_isImage && !_audioModeActive && _hwnd != IntPtr.Zero)
                {
                    MediaItem it = CurrentItem;
                    if (it != null && it.Kind == MediaKind.Video && _contentAspect > 0.05)
                    {
                        RECT wr;
                        if (Native.TryGetWindowRect(_hwnd, out wr) && wr.Width > 0 && wr.Height > 0)
                        {
                            double winRatio = wr.Width / (double)wr.Height;
                            double ar = _contentAspect;
                            double cover = winRatio > ar ? (wr.Width / (wr.Height * ar)) : (ar * wr.Height / wr.Width);
                            if (cover < 1.0) cover = 1.0;
                            if (cover <= 1.01)
                            {
                                // mpv 的 video-zoom 以 2 为底的对数计量（1.0 = 放大 2 倍）；
                                // 在刚好铺满的基础上再放大 4 物理像素（短边），压掉整像素取整误差
                                double f = cover * (1.0 + 4.0 / Math.Min(wr.Width, wr.Height));
                                z = Math.Log(f) / Math.Log(2.0);
                            }
                        }
                    }
                }
            }
            catch { z = 0; }
            if (double.IsNaN(_videoZoomApplied) || Math.Abs(z - _videoZoomApplied) > 0.0004)
            {
                _videoZoomApplied = z;
                try { if (_mpv != null && _mpvReady) _mpv.SetVideoZoom(z); } catch { }
                Diag.Log("VZOOM v={0:0.00000}", z);
            }
        }

        private void ApplyDwmLook()
        {
            if (_hwnd == IntPtr.Zero) return;
            bool rounded = !_isFullscreen && !_isMaximized;
            Native.ApplyWindowChromeLook(_hwnd, true, rounded);
            Native.SetSystemShadow(_hwnd, rounded);
            UpdateRootClip();
            UpdateVideoZoom();
        }

        // ============================ 界面构建 ============================

        private Style BuildTooltipStyle()
        {
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(25, 29, 37)));
            bd.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.PaddingProperty, new Thickness(9, 5, 9, 6));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            bd.AppendChild(cp);
            ControlTemplate tpl = new ControlTemplate(typeof(ToolTip));
            tpl.VisualTree = bd;
            Style s = new Style(typeof(ToolTip));
            s.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            s.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            s.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(236, 240, 247))));
            s.Setters.Add(new Setter(Control.FontFamilyProperty, Ui.FontFamily));
            s.Setters.Add(new Setter(Control.FontSizeProperty, 11.5));
            s.Seal();
            return s;
        }

        private static LinearGradientBrush BarGradient(Color c0, Color c1, Color c2, double p1, double p2)
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0.5, 0);
            b.EndPoint = new Point(0.5, 1);
            b.GradientStops.Add(new GradientStop(c0, 0));
            b.GradientStops.Add(new GradientStop(c1, p1));
            b.GradientStops.Add(new GradientStop(c2, p2));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush BarGradientUp(Color c0, Color c1, Color c2, double p1, double p2)
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0.5, 1);
            b.EndPoint = new Point(0.5, 0);
            b.GradientStops.Add(new GradientStop(c0, 0));
            b.GradientStops.Add(new GradientStop(c1, p1));
            b.GradientStops.Add(new GradientStop(c2, p2));
            b.Freeze();
            return b;
        }

        private void BuildUi()
        {
            Resources.Add(typeof(ToolTip), BuildTooltipStyle());

            _root = new Grid();
            // 近乎全透明的底色：保证整个叠加层始终可接收鼠标（alpha=0 的像素在分层窗口上会穿透）
            _root.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            _root.ClipToBounds = true;
            _root.Focusable = false;
            // 关闭输入法：避免中文输入法吞掉 P / Esc 等按键（都用 ImeProcessed 到达）
            InputMethod.SetIsInputMethodEnabled(_root, false);
            InputMethod.SetIsInputMethodEnabled(this, false);

            // ---------- 舞台 ----------
            _stage = new Grid();
            _stage.Background = new SolidColorBrush(Color.FromRgb(5, 6, 8));
            _stage.ClipToBounds = true;
            _root.Children.Add(_stage);

            // 舞台背景：视频播放时整体折叠，露出其下的 mpv 视频子窗口
            _imageView = new Image();
            _imageView.Stretch = Stretch.Uniform;
            _imageView.IsHitTestVisible = false;
            _imageView.Visibility = Visibility.Collapsed;
            _imageView.Opacity = 0;
            RenderOptions.SetBitmapScalingMode(_imageView, BitmapScalingMode.HighQuality);
            _stage.Children.Add(_imageView);

            _audioStage = new AudioStage();
            _audioStage.Visibility = Visibility.Collapsed;
            _stage.Children.Add(_audioStage);

            _dropStage = new DropStageView();
            _dropStage.ChooseFilesRequested += delegate { OpenFileDialog(); };
            _dropStage.DoubleClickRequested += delegate { OpenFileDialog(); };
            _stage.Children.Add(_dropStage);

            BuildErrorPanel();

            // ---------- 字幕层（视频之上、控件之下） ----------
            _subView = new SubtitleView();
            _subView.SetEnabled(_subEnabled);
            _root.Children.Add(_subView);

            // ---------- 顶部 / 底部 / 播放列表（Chrome） ----------
            _chrome = new Grid();
            _chrome.Opacity = 1;
            _root.Children.Add(_chrome);

            BuildTopBar();
            BuildBottomBar();
            BuildPlaylistPanel();
            BuildSubtitlePanel();
            BuildAudioPanel();
            BuildInfoPanel();

            _dropOverlay = new DropOverlayView();
            _root.Children.Add(_dropOverlay);

            BuildHud();

            // 初始空状态
            _playlistView.Items = _items;
            UpdatePresenceUi();
            ApplyModeButtons();
            SetVolumeInternal(_volume, false, true);
            UpdateIntervalLabel();
        }

        private void BuildTopBar()
        {
            _topBar = new Border();
            _topBar.Height = 52;
            _topBar.VerticalAlignment = VerticalAlignment.Top;
            _topBar.Padding = new Thickness(14, 0, 4, 0);
            _topBar.Background = BarGradient(Color.FromArgb(225, 0, 0, 0), Color.FromArgb(120, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 0.55, 1.0);
            _topBar.MouseLeftButtonDown += OnTitleBarMouseDown;
            _chrome.Children.Add(_topBar);

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _topBar.Child = g;

            LogoMark logo = new LogoMark();
            logo.Width = 22; logo.Height = 22;
            logo.VerticalAlignment = VerticalAlignment.Center;
            logo.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(logo, 0);
            g.Children.Add(logo);

            _titleText = new TextBlock();
            _titleText.Text = "PurePlay";
            _titleText.FontSize = 14.5;
            _titleText.FontWeight = FontWeights.SemiBold;
            _titleText.Foreground = Ui.BrText;
            _titleText.VerticalAlignment = VerticalAlignment.Center;
            _titleText.TextTrimming = TextTrimming.CharacterEllipsis;
            _titleText.Margin = new Thickness(0, 0, 12, 0);
            TextOptions.SetTextFormattingMode(_titleText, TextFormattingMode.Display);
            Grid.SetColumn(_titleText, 1);
            g.Children.Add(_titleText);

            _indexChip = new Border();
            _indexChip.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            _indexChip.CornerRadius = new CornerRadius(9);
            _indexChip.Padding = new Thickness(8, 2, 8, 3);
            _indexChip.VerticalAlignment = VerticalAlignment.Center;
            _indexChip.Margin = new Thickness(0, 0, 7, 0);
            _indexChip.Visibility = Visibility.Collapsed;
            _indexChipText = new TextBlock();
            _indexChipText.FontSize = 10.5;
            _indexChipText.Foreground = new SolidColorBrush(Color.FromRgb(198, 208, 223));
            _indexChipText.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            TextOptions.SetTextFormattingMode(_indexChipText, TextFormattingMode.Display);
            _indexChip.Child = _indexChipText;
            Grid.SetColumn(_indexChip, 2);
            g.Children.Add(_indexChip);

            _formatChip = new Border();
            _formatChip.CornerRadius = new CornerRadius(8);
            _formatChip.BorderThickness = new Thickness(1);
            _formatChip.Padding = new Thickness(8, 2, 8, 3);
            _formatChip.VerticalAlignment = VerticalAlignment.Center;
            _formatChip.Margin = new Thickness(0, 0, 8, 0);
            _formatChip.Visibility = Visibility.Collapsed;
            _formatChipText = new TextBlock();
            _formatChipText.FontSize = 10.2;
            _formatChipText.FontWeight = FontWeights.Bold;
            _formatChipText.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            TextOptions.SetTextFormattingMode(_formatChipText, TextFormattingMode.Display);
            _formatChip.Child = _formatChipText;
            Grid.SetColumn(_formatChip, 3);
            g.Children.Add(_formatChip);

            StackPanel wins = new StackPanel();
            wins.Orientation = Orientation.Horizontal;
            wins.VerticalAlignment = VerticalAlignment.Center;
            _minBtn = new IconButton(Glyph.Minimize, 42, 42, 14, "最小化");
            _minBtn.Compact = true;
            _minBtn.Margin = new Thickness(1, 0, 0, 0);
            _minBtn.Click += delegate { MinimizeWindow(); };
            _maxBtn = new IconButton(Glyph.Maximize, 42, 42, 14, "最大化");
            _maxBtn.Compact = true;
            _maxBtn.Margin = new Thickness(1, 0, 0, 0);
            _maxBtn.Click += delegate { ToggleMaximize(); };
            _closeBtn = new IconButton(Glyph.Close, 42, 42, 14, "关闭");
            _closeBtn.Compact = true;
            _closeBtn.DangerHover = true;
            _closeBtn.Margin = new Thickness(1, 0, 2, 0);
            _closeBtn.Click += delegate { Close(); };
            wins.Children.Add(_minBtn);
            wins.Children.Add(_maxBtn);
            wins.Children.Add(_closeBtn);
            Grid.SetColumn(wins, 4);
            g.Children.Add(wins);
        }

        private void BuildBottomBar()
        {
            _bottomBar = new Border();
            _bottomBar.VerticalAlignment = VerticalAlignment.Bottom;
            _bottomBar.Visibility = Visibility.Collapsed;
            _bottomBar.Background = BarGradientUp(Color.FromArgb(242, 0, 0, 0), Color.FromArgb(175, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 0.52, 1.0);
            _chrome.Children.Add(_bottomBar);

            Grid g = new Grid();
            g.Margin = new Thickness(20, 0, 20, 10);
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(54) });
            _bottomBar.Child = g;

            // 进度行
            Grid prog = new Grid();
            prog.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            prog.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            prog.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            _curTime = new TextBlock();
            _curTime.Text = "00:00";
            _curTime.FontSize = 11.5;
            _curTime.Foreground = new SolidColorBrush(Color.FromRgb(214, 222, 234));
            _curTime.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            _curTime.VerticalAlignment = VerticalAlignment.Center;
            _curTime.HorizontalAlignment = HorizontalAlignment.Left;
            _curTime.Margin = new Thickness(2, 2, 0, 0);
            Grid.SetColumn(_curTime, 0);
            prog.Children.Add(_curTime);

            _seekBar = new SeekBar();
            _seekBar.VerticalAlignment = VerticalAlignment.Center;
            _seekBar.Margin = new Thickness(8, 0, 8, 0);
            _seekBar.SeekStarted += delegate { _seeking = true; _pendingSeekRatio = _seekBar.Ratio; NoteActivity(); };
            _seekBar.SeekChanged += OnSeekChanged;
            _seekBar.SeekCompleted += OnSeekCompleted;
            Grid.SetColumn(_seekBar, 1);
            prog.Children.Add(_seekBar);

            _totalTime = new TextBlock();
            _totalTime.Text = "--:--";
            _totalTime.FontSize = 11.5;
            _totalTime.Foreground = new SolidColorBrush(Color.FromRgb(148, 160, 177));
            _totalTime.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            _totalTime.VerticalAlignment = VerticalAlignment.Center;
            _totalTime.HorizontalAlignment = HorizontalAlignment.Right;
            _totalTime.TextAlignment = TextAlignment.Right;
            _totalTime.Margin = new Thickness(0, 2, 8, 0);
            Grid.SetColumn(_totalTime, 2);
            prog.Children.Add(_totalTime);

            Grid.SetRow(prog, 0);
            g.Children.Add(prog);

            // 控制行：三栏对称布局 —— 左：音量；中：传送控件组（播放/暂停为正中，±15 秒、上一首/下一首左右镜像）；右：轮播间隔 / 播放列表 / 全屏
            // 左右两栏等宽（*），中间栏为自动宽度 → 播放键始终位于窗口水平正中
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.HorizontalAlignment = HorizontalAlignment.Stretch;
            _ctrlRow = row;
            Viewbox ctlBox = new Viewbox();
            ctlBox.Stretch = Stretch.Uniform;
            ctlBox.StretchDirection = StretchDirection.DownOnly;
            ctlBox.HorizontalAlignment = HorizontalAlignment.Center;
            ctlBox.VerticalAlignment = VerticalAlignment.Center;
            ctlBox.Child = row;
            Grid.SetRow(ctlBox, 1);
            g.Children.Add(ctlBox);
            _bottomBar.SizeChanged += delegate { UpdateCtrlRowWidth(); };

            StackPanel transport = new StackPanel();
            transport.Orientation = Orientation.Horizontal;
            transport.VerticalAlignment = VerticalAlignment.Center;
            transport.HorizontalAlignment = HorizontalAlignment.Center;
            // 以播放键为轴左右镜像：间距对称（prev↔next、back15↔fwd15 尺寸与边距完全一致）
            _prevBtn = new IconButton(Glyph.Prev, 34, 40, 19, "上一首");
            _prevBtn.Margin = new Thickness(0, 0, 4, 0);
            _prevBtn.Click += delegate { PrevTrack(); };
            _backBtn = new IconButton(Glyph.Back15, 42, 40, 25, "后退 15 秒 (←)");
            _backBtn.Margin = new Thickness(0, 0, 4, 0);
            _backBtn.Click += delegate { SeekRelative(-15); };
            _playBtn = new IconButton(Glyph.Play, 48, 48, 27, "播放 / 暂停 (空格)");
            _playBtn.Primary = true;
            _playBtn.Margin = new Thickness(4, 0, 4, 0);
            _playBtn.Click += delegate { TogglePlayPause(); };
            _fwdBtn = new IconButton(Glyph.Fwd15, 42, 40, 25, "前进 15 秒 (→)");
            _fwdBtn.Margin = new Thickness(4, 0, 4, 0);
            _fwdBtn.Click += delegate { SeekRelative(15); };
            _nextBtn = new IconButton(Glyph.Next, 34, 40, 19, "下一首");
            _nextBtn.Margin = new Thickness(0, 0, 0, 0);
            _nextBtn.Click += delegate { NextTrack(); };
            transport.Children.Add(_prevBtn);
            transport.Children.Add(_backBtn);
            transport.Children.Add(_playBtn);
            transport.Children.Add(_fwdBtn);
            transport.Children.Add(_nextBtn);
            Grid.SetColumn(transport, 1);
            row.Children.Add(transport);

            StackPanel vol = new StackPanel();
            vol.Orientation = Orientation.Horizontal;
            vol.VerticalAlignment = VerticalAlignment.Center;
            vol.HorizontalAlignment = HorizontalAlignment.Left;
            vol.Margin = new Thickness(0);
            _volumeBtn = new IconButton(Glyph.VolumeHigh, 32, 36, 20, "静音 / 取消静音");
            _volumeBtn.Click += delegate { ToggleMute(); };
            _volumeBar = new VolumeBar();
            _volumeBar.Width = 82;
            _volumeBar.VerticalAlignment = VerticalAlignment.Center;
            _volumeBar.Margin = new Thickness(1, 0, 0, 0);
            _volumeBar.VolumeChanged += OnVolumeSliderChanged;
            _volumePct = new TextBlock();
            _volumePct.Width = 36;
            _volumePct.FontSize = 11;
            _volumePct.Foreground = new SolidColorBrush(Color.FromRgb(178, 190, 207));
            _volumePct.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            _volumePct.VerticalAlignment = VerticalAlignment.Center;
            _volumePct.TextAlignment = TextAlignment.Right;
            _volumePct.Margin = new Thickness(5, 0, 0, 0);
            vol.Children.Add(_volumeBtn);
            vol.Children.Add(_volumeBar);
            vol.Children.Add(_volumePct);
            _audioBtn = new IconButton(Glyph.AudioTrack, 32, 36, 19, "音轨（配音语言）选择");
            _audioBtn.Margin = new Thickness(8, 0, 0, 0);
            _audioBtn.Visibility = Visibility.Collapsed;
            _audioBtn.Click += delegate { SetAudioPanelOpen(!_audioPanelOpen); };
            vol.Children.Add(_audioBtn);
            Grid.SetColumn(vol, 0);
            row.Children.Add(vol);

            StackPanel interval = new StackPanel();
            interval.Orientation = Orientation.Horizontal;
            interval.VerticalAlignment = VerticalAlignment.Center;
            interval.Margin = new Thickness(0, 0, 14, 0);
            _intervalMinus = new IconButton(Glyph.Minus, 26, 32, 12, "缩短图片轮播间隔");
            _intervalMinus.Click += delegate { StepSlideshow(-1); };
            _intervalLabel = new TextBlock();
            _intervalLabel.Text = "图片 5 秒";
            _intervalLabel.FontSize = 11.2;
            _intervalLabel.Foreground = new SolidColorBrush(Color.FromRgb(184, 195, 211));
            _intervalLabel.VerticalAlignment = VerticalAlignment.Center;
            _intervalLabel.TextAlignment = TextAlignment.Center;
            _intervalLabel.MinWidth = 66;
            _intervalLabel.Margin = new Thickness(3, 0, 3, 0);
            _intervalLabel.ToolTip = "图片轮播间隔：用两侧 − / + 调整";
            _intervalLabel.Width = 66;
            _intervalPlus = new IconButton(Glyph.Plus, 26, 32, 12, "延长图片轮播间隔");
            _intervalPlus.Click += delegate { StepSlideshow(1); };
            interval.Children.Add(_intervalMinus);
            interval.Children.Add(_intervalLabel);
            interval.Children.Add(_intervalPlus);

            StackPanel right = new StackPanel();
            right.Orientation = Orientation.Horizontal;
            right.VerticalAlignment = VerticalAlignment.Center;
            right.HorizontalAlignment = HorizontalAlignment.Right;
            right.Margin = new Thickness(0);
            _playlistBtn = new IconButton(Glyph.Playlist, 38, 38, 20, "隐藏 / 显示播放列表 (Ctrl+L)");
            _playlistBtn.Margin = new Thickness(0, 0, 4, 0);
            _playlistBtn.Click += delegate { SetPlaylist(!_playlistRequested); };
            _fullscreenBtn = new IconButton(Glyph.Fullscreen, 38, 38, 20, "切换全屏 (Alt+Enter / 鼠标中键)");
            _fullscreenBtn.Click += delegate { ToggleFullscreen(); };
            _subBtn = new IconButton(Glyph.Subtitle, 38, 38, 21, "字幕：开关 / 载入（最多两组）");
            _subBtn.Margin = new Thickness(0, 0, 4, 0);
            _subBtn.Click += delegate { SetSubPanelOpen(!_subPanelOpen); };
            _infoBtn = new IconButton(Glyph.Info, 38, 38, 21, "文件详情");
            _infoBtn.Margin = new Thickness(0, 0, 4, 0);
            _infoBtn.Click += delegate { SetInfoPanelOpen(!_infoPanelOpen); };
            right.Children.Add(interval);
            right.Children.Add(_infoBtn);
            right.Children.Add(_subBtn);
            right.Children.Add(_playlistBtn);
            right.Children.Add(_fullscreenBtn);
            Grid.SetColumn(right, 2);
            row.Children.Add(right);
        }

        // 控制行宽度同步：正常宽度下铺满底栏（左右两栏等宽 → 播放键居中）；过窄时按最小设计宽度交由 Viewbox 等比缩小
        private const double CtrlRowMinWidth = 830;
        private void UpdateCtrlRowWidth()
        {
            try
            {
                if (_ctrlRow == null || _bottomBar == null) return;
                double avail = _bottomBar.ActualWidth - 40; // 与底部 Grid 的左右 Margin(20) 对应
                if (avail <= 0) return;
                double w = Math.Max(CtrlRowMinWidth, Math.Floor(avail));
                if (double.IsNaN(_ctrlRow.Width) || Math.Abs(_ctrlRow.Width - w) > 0.5) _ctrlRow.Width = w;
            }
            catch { }
        }

        private void BuildPlaylistPanel()
        {
            _playlistPanel = new Border();
            _playlistPanel.Width = PlaylistW;
            _playlistPanel.HorizontalAlignment = HorizontalAlignment.Right;
            _playlistPanel.VerticalAlignment = VerticalAlignment.Stretch;
            _playlistPanel.Margin = new Thickness(0, 58, 10, 98);
            _playlistPanel.Background = new SolidColorBrush(Color.FromArgb(246, 18, 21, 27));
            _playlistPanel.BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            _playlistPanel.BorderThickness = new Thickness(1);
            _playlistPanel.CornerRadius = new CornerRadius(16);
            _playlistPanel.Visibility = Visibility.Collapsed;
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.BlurRadius = 28; shadow.ShadowDepth = 8; shadow.Direction = 270; shadow.Color = Colors.Black; shadow.Opacity = 0.5;
            _playlistPanel.Effect = shadow;
            _chrome.Children.Add(_playlistPanel);

            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(58) });
            _playlistPanel.Child = g;

            // 头部
            Grid header = new Grid();
            header.Margin = new Thickness(14, 0, 8, 0);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock title = new TextBlock();
            title.Text = "播放列表";
            title.FontSize = 13.5;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Ui.BrText;
            title.VerticalAlignment = VerticalAlignment.Center;
            TextOptions.SetTextFormattingMode(title, TextFormattingMode.Display);
            Grid.SetColumn(title, 0);
            header.Children.Add(title);

            Border countChip = new Border();
            countChip.Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
            countChip.CornerRadius = new CornerRadius(9);
            countChip.Padding = new Thickness(7, 1, 7, 2);
            countChip.VerticalAlignment = VerticalAlignment.Center;
            countChip.Margin = new Thickness(8, 0, 0, 0);
            _playlistCountText = new TextBlock();
            _playlistCountText.Text = "0 项";
            _playlistCountText.FontSize = 10.2;
            _playlistCountText.Foreground = new SolidColorBrush(Color.FromRgb(190, 201, 218));
            TextOptions.SetTextFormattingMode(_playlistCountText, TextFormattingMode.Display);
            countChip.Child = _playlistCountText;
            Grid.SetColumn(countChip, 1);
            header.Children.Add(countChip);

            PillButton clearBtn = new PillButton("清空", false, 26, 11.2);
            clearBtn.PadH = 10;
            clearBtn.Radius = 13;
            clearBtn.VerticalAlignment = VerticalAlignment.Center;
            clearBtn.Margin = new Thickness(0, 0, 2, 0);
            clearBtn.ToolTip = "清空播放列表";
            ToolTipService.SetInitialShowDelay(clearBtn, 500);
            clearBtn.Click += delegate { ClearPlaylist(); };
            Grid.SetColumn(clearBtn, 3);
            header.Children.Add(clearBtn);

            IconButton closeList = new IconButton(Glyph.Close, 26, 26, 12, "收起播放列表");
            closeList.Compact = true;
            closeList.VerticalAlignment = VerticalAlignment.Center;
            closeList.Click += delegate { SetPlaylist(false); };
            Grid.SetColumn(closeList, 4);
            header.Children.Add(closeList);

            Grid.SetRow(header, 0);
            g.Children.Add(header);

            Border sep = new Border();
            sep.Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255));
            Grid.SetRow(sep, 1);
            g.Children.Add(sep);

            _playlistView = new PlaylistView();
            _playlistView.Margin = new Thickness(0, 2, 0, 2);
            _playlistView.GetCurrentIndex = delegate { return _currentIndex; };
            _playlistView.GetSlideshowSeconds = delegate { return _slideshowSeconds; };
            _playlistView.IsPlaying = delegate { return _isPlaying; };
            _playlistView.ItemActivated += OnPlaylistItemActivated;
            _playlistView.RemoveRequested += OnPlaylistRemoveRequested;
            _playlistView.ClearRequested += delegate { ClearPlaylist(); };
            _playlistView.RevealRequested += OnPlaylistRevealRequested;
            Grid.SetRow(_playlistView, 2);
            g.Children.Add(_playlistView);

            // 底部：播放顺序切换
            Border foot = new Border();
            foot.Margin = new Thickness(10, 5, 10, 10);
            foot.Background = new SolidColorBrush(Color.FromArgb(16, 0, 0, 0));
            foot.BorderBrush = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255));
            foot.BorderThickness = new Thickness(1);
            foot.CornerRadius = new CornerRadius(11);
            foot.Padding = new Thickness(3);
            Grid.SetRow(foot, 3);
            g.Children.Add(foot);

            Grid mg = new Grid();
            for (int i = 0; i < 4; i++) mg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.Child = mg;

            ModeButton bOrder = new ModeButton(PlayMode.Sequential, "顺序", "顺序播放：按列表从上到下依次播放，播完回到第一项");
            ModeButton bRev = new ModeButton(PlayMode.Reverse, "倒序", "倒序播放：从下到上倒着播放，播完回到最后一项");
            ModeButton bOne = new ModeButton(PlayMode.RepeatOne, "单曲循环", "单曲循环：始终重复当前这一项");
            ModeButton bShuffle = new ModeButton(PlayMode.Shuffle, "随机顺序", "随机顺序：随机挑选下一项，上一首可按历史回退");
            _modeButtons.Add(bOrder); _modeButtons.Add(bRev); _modeButtons.Add(bOne); _modeButtons.Add(bShuffle);
            for (int i = 0; i < _modeButtons.Count; i++)
            {
                ModeButton b = _modeButtons[i];
                b.Margin = new Thickness(1, 0, 1, 0);
                b.Click += OnModeButtonClick;
                Grid.SetColumn(b, i);
                mg.Children.Add(b);
            }
            ApplyModeButtons();
        }

        private void BuildSubtitlePanel()
        {
            _subPanel = new Border();
            _subPanel.Width = 392;
            _subPanel.HorizontalAlignment = HorizontalAlignment.Right;
            _subPanel.VerticalAlignment = VerticalAlignment.Bottom;
            _subPanel.Margin = new Thickness(0, 0, 16, 104);
            _subPanel.Background = new SolidColorBrush(Color.FromArgb(247, 18, 21, 27));
            _subPanel.BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            _subPanel.BorderThickness = new Thickness(1);
            _subPanel.CornerRadius = new CornerRadius(16);
            _subPanel.Visibility = Visibility.Collapsed;
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.BlurRadius = 28; shadow.ShadowDepth = 8; shadow.Direction = 270; shadow.Color = Colors.Black; shadow.Opacity = 0.5;
            _subPanel.Effect = shadow;
            _root.Children.Add(_subPanel);

            StackPanel sp = new StackPanel();
            sp.Margin = new Thickness(14, 11, 10, 12);
            _subPanel.Child = sp;

            // 头部：标题 + 开/关 + 收起
            Grid header = new Grid();
            header.Margin = new Thickness(2, 0, 0, 0);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock title = new TextBlock();
            title.Text = "字幕";
            title.FontSize = 13.5;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Ui.BrText;
            title.VerticalAlignment = VerticalAlignment.Center;
            TextOptions.SetTextFormattingMode(title, TextFormattingMode.Display);
            Grid.SetColumn(title, 0);
            header.Children.Add(title);

            _subToggleBtn = new PillButton("字幕：开", true, 26, 11.2);
            _subToggleBtn.PadH = 12;
            _subToggleBtn.Radius = 13;
            _subToggleBtn.VerticalAlignment = VerticalAlignment.Center;
            _subToggleBtn.Margin = new Thickness(0, 0, 4, 0);
            _subToggleBtn.ToolTip = "显示 / 关闭字幕（不影响已载入的字幕文件）";
            ToolTipService.SetInitialShowDelay(_subToggleBtn, 500);
            _subToggleBtn.Click += delegate { ToggleSubtitlesEnabled(); };
            Grid.SetColumn(_subToggleBtn, 1);
            header.Children.Add(_subToggleBtn);

            IconButton closeBtn = new IconButton(Glyph.Close, 26, 26, 12, "收起字幕面板");
            closeBtn.Compact = true;
            closeBtn.VerticalAlignment = VerticalAlignment.Center;
            closeBtn.Click += delegate { SetSubPanelOpen(false); };
            Grid.SetColumn(closeBtn, 2);
            header.Children.Add(closeBtn);
            sp.Children.Add(header);

            Border sep = new Border();
            sep.Height = 1;
            sep.Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255));
            sep.Margin = new Thickness(0, 9, 4, 2);
            sp.Children.Add(sep);

            sp.Children.Add(BuildSubtitleRow(1, out _subName1));
            sp.Children.Add(BuildSubtitleRow(2, out _subName2));

            TextBlock hint = new TextBlock();
            hint.Text = "与视频同名的 .srt / .ass / .ssa / .vtt 会自动载入；两组字幕可同时显示（第 1 组在下、第 2 组在上）";
            hint.FontSize = 10.6;
            hint.Foreground = Ui.BrText3;
            hint.TextWrapping = TextWrapping.Wrap;
            hint.LineHeight = 16;
            hint.Margin = new Thickness(2, 11, 6, 0);
            TextOptions.SetTextFormattingMode(hint, TextFormattingMode.Display);
            sp.Children.Add(hint);

            RefreshSubtitleUi();
        }

        private Grid BuildSubtitleRow(int group, out TextBlock nameBlock)
        {
            Grid row = new Grid();
            row.Margin = new Thickness(0, 7, 0, 0);
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock lab = new TextBlock();
            lab.Text = "字幕 " + group;
            lab.FontSize = 11.6;
            lab.Foreground = new SolidColorBrush(Color.FromRgb(190, 201, 218));
            lab.VerticalAlignment = VerticalAlignment.Center;
            TextOptions.SetTextFormattingMode(lab, TextFormattingMode.Display);
            Grid.SetColumn(lab, 0);
            row.Children.Add(lab);

            nameBlock = new TextBlock();
            nameBlock.Text = "未载入";
            nameBlock.FontSize = 11.6;
            nameBlock.Foreground = Ui.BrText3;
            nameBlock.VerticalAlignment = VerticalAlignment.Center;
            nameBlock.TextTrimming = TextTrimming.CharacterEllipsis;
            nameBlock.Margin = new Thickness(0, 0, 8, 0);
            TextOptions.SetTextFormattingMode(nameBlock, TextFormattingMode.Display);
            Grid.SetColumn(nameBlock, 1);
            row.Children.Add(nameBlock);

            PillButton load = new PillButton("载入…", false, 26, 11.2);
            load.PadH = 10;
            load.Radius = 13;
            load.VerticalAlignment = VerticalAlignment.Center;
            load.Margin = new Thickness(0, 0, 5, 0);
            load.ToolTip = "浏览计算机，选择字幕文件（SRT / ASS / SSA / VTT）";
            ToolTipService.SetInitialShowDelay(load, 500);
            int g1 = group;
            load.Click += delegate { PickSubtitleFile(g1); };
            Grid.SetColumn(load, 2);
            row.Children.Add(load);

            PillButton clr = new PillButton("清除", false, 26, 11.2);
            clr.PadH = 10;
            clr.Radius = 13;
            clr.VerticalAlignment = VerticalAlignment.Center;
            clr.Margin = new Thickness(0, 0, 4, 0);
            clr.ToolTip = "清除这一组字幕";
            ToolTipService.SetInitialShowDelay(clr, 500);
            clr.Click += delegate { ClearSubtitleGroup(g1); };
            Grid.SetColumn(clr, 3);
            row.Children.Add(clr);
            return row;
        }

        // ============================ 音轨（多语言配音） ============================

        private void BuildAudioPanel()
        {
            _audioPanel = new Border();
            _audioPanel.Width = 336;
            _audioPanel.HorizontalAlignment = HorizontalAlignment.Left;
            _audioPanel.VerticalAlignment = VerticalAlignment.Bottom;
            _audioPanel.Margin = new Thickness(20, 0, 0, 104);
            _audioPanel.Background = new SolidColorBrush(Color.FromArgb(247, 18, 21, 27));
            _audioPanel.BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            _audioPanel.BorderThickness = new Thickness(1);
            _audioPanel.CornerRadius = new CornerRadius(16);
            _audioPanel.Visibility = Visibility.Collapsed;
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.BlurRadius = 28; shadow.ShadowDepth = 8; shadow.Direction = 270; shadow.Color = Colors.Black; shadow.Opacity = 0.5;
            _audioPanel.Effect = shadow;
            _root.Children.Add(_audioPanel);

            StackPanel sp = new StackPanel();
            sp.Margin = new Thickness(14, 11, 10, 12);
            _audioPanel.Child = sp;

            Grid header = new Grid();
            header.Margin = new Thickness(2, 0, 0, 0);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock title = new TextBlock();
            title.Text = "音轨（配音语言）";
            title.FontSize = 13.5;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Ui.BrText;
            title.VerticalAlignment = VerticalAlignment.Center;
            TextOptions.SetTextFormattingMode(title, TextFormattingMode.Display);
            Grid.SetColumn(title, 0);
            header.Children.Add(title);

            IconButton closeBtn = new IconButton(Glyph.Close, 26, 26, 12, "收起音轨面板");
            closeBtn.Compact = true;
            closeBtn.VerticalAlignment = VerticalAlignment.Center;
            closeBtn.Click += delegate { SetAudioPanelOpen(false); };
            Grid.SetColumn(closeBtn, 1);
            header.Children.Add(closeBtn);
            sp.Children.Add(header);

            Border sep = new Border();
            sep.Height = 1;
            sep.Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255));
            sep.Margin = new Thickness(0, 9, 4, 2);
            sp.Children.Add(sep);

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            sv.MaxHeight = 260;
            sv.Margin = new Thickness(0, 0, 2, 0);
            _audioListPanel = new StackPanel();
            sv.Content = _audioListPanel;
            sp.Children.Add(sv);

            TextBlock hint = new TextBlock();
            hint.Text = "默认自动使用文件内置的默认配音；也可在这里手动切换其他语言音轨，切歌后恢复默认";
            hint.FontSize = 10.6;
            hint.Foreground = Ui.BrText3;
            hint.TextWrapping = TextWrapping.Wrap;
            hint.LineHeight = 16;
            hint.Margin = new Thickness(2, 9, 6, 0);
            TextOptions.SetTextFormattingMode(hint, TextFormattingMode.Display);
            sp.Children.Add(hint);

            RefreshAudioUi();
        }

        // ============================ 文件详情（悬浮面板） ============================

        private void BuildInfoPanel()
        {
            _infoPanel = new Border();
            _infoPanel.Width = 372;
            _infoPanel.HorizontalAlignment = HorizontalAlignment.Right;
            _infoPanel.VerticalAlignment = VerticalAlignment.Bottom;
            _infoPanel.Margin = new Thickness(0, 0, 16, 104);
            _infoPanel.Background = new SolidColorBrush(Color.FromArgb(247, 18, 21, 27));
            _infoPanel.BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            _infoPanel.BorderThickness = new Thickness(1);
            _infoPanel.CornerRadius = new CornerRadius(16);
            _infoPanel.Visibility = Visibility.Collapsed;
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.BlurRadius = 28; shadow.ShadowDepth = 8; shadow.Direction = 270; shadow.Color = Colors.Black; shadow.Opacity = 0.5;
            _infoPanel.Effect = shadow;
            _root.Children.Add(_infoPanel);

            StackPanel sp = new StackPanel();
            sp.Margin = new Thickness(14, 11, 10, 13);
            _infoPanel.Child = sp;

            Grid header = new Grid();
            header.Margin = new Thickness(2, 0, 0, 0);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock title = new TextBlock();
            title.Text = "文件详情";
            title.FontSize = 13.5;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Ui.BrText;
            title.VerticalAlignment = VerticalAlignment.Center;
            TextOptions.SetTextFormattingMode(title, TextFormattingMode.Display);
            Grid.SetColumn(title, 0);
            header.Children.Add(title);

            IconButton closeBtn = new IconButton(Glyph.Close, 26, 26, 12, "收起文件详情");
            closeBtn.Compact = true;
            closeBtn.VerticalAlignment = VerticalAlignment.Center;
            closeBtn.Click += delegate { SetInfoPanelOpen(false); };
            Grid.SetColumn(closeBtn, 1);
            header.Children.Add(closeBtn);
            sp.Children.Add(header);

            Border sep = new Border();
            sep.Height = 1;
            sep.Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255));
            sep.Margin = new Thickness(0, 9, 4, 2);
            sp.Children.Add(sep);

            _infoName = new TextBlock();
            _infoName.FontSize = 12.8;
            _infoName.FontWeight = FontWeights.SemiBold;
            _infoName.Foreground = Ui.BrText;
            _infoName.TextTrimming = TextTrimming.CharacterEllipsis;
            _infoName.Margin = new Thickness(2, 8, 6, 0);
            TextOptions.SetTextFormattingMode(_infoName, TextFormattingMode.Display);
            sp.Children.Add(_infoName);

            _infoPath = new TextBlock();
            _infoPath.FontSize = 10.4;
            _infoPath.Foreground = Ui.BrText3;
            _infoPath.TextTrimming = TextTrimming.CharacterEllipsis;
            _infoPath.Margin = new Thickness(2, 3, 6, 0);
            TextOptions.SetTextFormattingMode(_infoPath, TextFormattingMode.Display);
            sp.Children.Add(_infoPath);

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            sv.MaxHeight = 380;
            sv.Margin = new Thickness(0, 8, 2, 0);
            _infoRows = new StackPanel();
            sv.Content = _infoRows;
            sp.Children.Add(sv);
        }

        private void SetInfoPanelOpen(bool open)
        {
            if (_infoPanelOpen == open) return;
            if (open)
            {
                if (CurrentItem == null) return;
                if (_subPanelOpen) SetSubPanelOpen(false);
                if (_audioPanelOpen) SetAudioPanelOpen(false);
            }
            _infoPanelOpen = open;
            _infoPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (_infoBtn != null) _infoBtn.SetActive(open);
            if (open) RefreshInfoPanel();
            NoteActivity();
            Diag.Log("INFO_PANEL open={0}", open ? 1 : 0);
        }

        private void AddInfoRow(string label, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            Grid row = new Grid();
            row.Margin = new Thickness(2, 0, 4, 6);
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock lab = new TextBlock();
            lab.Text = label;
            lab.FontSize = 11.2;
            lab.Foreground = Ui.BrText2;
            lab.VerticalAlignment = VerticalAlignment.Top;
            lab.Margin = new Thickness(0, 1, 0, 0);
            TextOptions.SetTextFormattingMode(lab, TextFormattingMode.Display);
            Grid.SetColumn(lab, 0);
            row.Children.Add(lab);

            TextBlock val = new TextBlock();
            val.Text = value;
            val.FontSize = 11.8;
            val.Foreground = Ui.BrText;
            val.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            val.TextWrapping = TextWrapping.Wrap;
            val.LineHeight = 17;
            TextOptions.SetTextFormattingMode(val, TextFormattingMode.Display);
            Grid.SetColumn(val, 1);
            row.Children.Add(val);
            _infoRows.Children.Add(row);
        }

        private static string FormatByteSize(long bytes)
        {
            if (bytes < 0) return "";
            if (bytes < 1024) return bytes + " B";
            string[] units = { "KB", "MB", "GB", "TB" };
            double v = bytes / 1024.0;
            int u = 0;
            while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
            return v.ToString(v >= 100 ? "0.#" : "0.##", System.Globalization.CultureInfo.InvariantCulture) + " " + units[u];
        }

        private static string FormatBitrate(double bps)
        {
            if (double.IsNaN(bps) || double.IsInfinity(bps) || bps <= 0) return "";
            if (bps >= 1000000) return (bps / 1000000.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " Mbps";
            if (bps >= 1000) return (bps / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " kbps";
            return Math.Round(bps) + " bps";
        }

        private static string FormatFps(double fps)
        {
            if (double.IsNaN(fps) || double.IsInfinity(fps) || fps <= 0) return "";
            double rounded = Math.Round(fps);
            if (Math.Abs(fps - rounded) < 0.01) return ((int)rounded) + " fps";
            return fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " fps";
        }

        // FFmpeg / mpv 的编码器长名通常形如 "H.264 / AVC / MPEG-4 AVC / MPEG-4 part 10"，保留前两段即可读且信息足够
        private static string CodecLabel(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            int cut = s.IndexOf(" / ", StringComparison.Ordinal);
            if (cut > 0)
            {
                int cut2 = s.IndexOf(" / ", cut + 3, StringComparison.Ordinal);
                if (cut2 > cut) s = s.Substring(0, cut2);
            }
            if (s.Length > 46) s = s.Substring(0, 45).TrimEnd() + "…";
            return s;
        }

        private static string ContainerLabel(string mpvFormat, string ext)
        {
            string f = (mpvFormat ?? "").ToLowerInvariant();
            string e = (ext ?? "").ToUpperInvariant();
            if (f.IndexOf("matroska") >= 0 || f.IndexOf("webm") >= 0) return e == "WEBM" ? "WebM" : "MKV（Matroska）";
            if (f.IndexOf("mp4") >= 0 || f.IndexOf("mov") >= 0) return e == "MOV" ? "MOV（QuickTime）" : (e == "M4V" ? "M4V（MP4）" : "MP4");
            if (f.IndexOf("avi") >= 0) return "AVI";
            if (f.IndexOf("flv") >= 0) return "FLV";
            if (f.IndexOf("mpegts") >= 0) return "MPEG-TS";
            if (f.IndexOf("mpeg") >= 0) return "MPEG";
            if (f.IndexOf("asf") >= 0) return "ASF / WMV";
            if (f.IndexOf("ogg") >= 0) return e == "OGV" ? "OGG（Ogg 视频）" : "OGG";
            if (f.IndexOf("mp3") >= 0) return "MP3";
            if (f.IndexOf("wav") >= 0) return "WAV";
            if (f.IndexOf("flac") >= 0) return "FLAC";
            if (f.IndexOf("aac") >= 0 || f.IndexOf("adts") >= 0) return "AAC";
            if (f.IndexOf("aiff") >= 0) return "AIFF";
            return string.IsNullOrEmpty(e) ? "" : e;
        }

        private static string AudioParamsLabel(MpvEngine.MediaInfo mi)
        {
            List<string> parts = new List<string>();
            int ch = mi.AudioChannels;
            if (ch == 1) parts.Add("单声道");
            else if (ch == 2) parts.Add("立体声");
            else if (ch == 6) parts.Add("5.1 声道");
            else if (ch == 8) parts.Add("7.1 声道");
            else if (ch > 0) parts.Add(ch + " 声道");
            if (mi.AudioSampleRate > 0)
            {
                double khz = mi.AudioSampleRate / 1000.0;
                parts.Add(khz.ToString(Math.Abs(khz - Math.Round(khz)) < 0.001 ? "0" : "0.#", System.Globalization.CultureInfo.InvariantCulture) + " kHz");
            }
            if (mi.AudioBitrate > 0) parts.Add(FormatBitrate(mi.AudioBitrate));
            return string.Join(" · ", parts.ToArray());
        }

        private void RefreshInfoPanel()
        {
            if (_infoRows == null) return;
            MediaItem it = CurrentItem;
            if (it == null)
            {
                _infoRows.Children.Clear();
                if (_infoPanelOpen) SetInfoPanelOpen(false);
                return;
            }
            _infoName.Text = it.FileName;
            _infoName.ToolTip = it.Path;
            _infoPath.Text = it.Path;
            _infoPath.ToolTip = it.Path;
            _infoRows.Children.Clear();
            Diag.Log("INFO_REFRESH idx={0} kind={1} ready={2} dur={3:0.00} px={4}x{5}", _currentIndex, it.Kind, _mediaReady ? 1 : 0, _mediaDuration, _contentPxW, _contentPxH);

            long fileSize = 0;
            try
            {
                FileInfo fi = new FileInfo(it.Path);
                if (fi.Exists) fileSize = fi.Length;
            }
            catch { }

            AddInfoRow("类型", MediaCatalog.KindLabel(it.Kind));

            if (it.Kind == MediaKind.Image)
            {
                AddInfoRow("格式", ContainerLabel("", it.Extension));
                AddInfoRow("文件大小", FormatByteSize(fileSize));
                if (_isImage && _contentPxW > 0 && _contentPxH > 0) AddInfoRow("画面分辨率", _contentPxW + " × " + _contentPxH);
                AddInfoRow("轮播间隔", _slideshowSeconds + " 秒 / 张");
                return;
            }

            bool ready = _mediaReady && _mpv != null && _mpvReady && !_isImage;
            MpvEngine.MediaInfo mi = null;
            if (ready)
            {
                try { mi = _mpv.GetMediaInfo(); } catch { mi = null; }
            }
            AddInfoRow("格式", mi != null ? ContainerLabel(mi.FileFormat, it.Extension) : it.Extension);
            AddInfoRow("文件大小", FormatByteSize(fileSize));

            double dur = _mediaDuration > 0.05 ? _mediaDuration : it.Duration;
            if (dur > 0.05) AddInfoRow("时长", FormatUtil.Time(dur));
            else if (!ready) AddInfoRow("时长", _errorShown ? "无法读取（文件无法解码）" : "读取中…");

            if (mi == null) return;
            Diag.Log("INFO_DATA format=\"{0}\" size={1} dur={2:0.00} res={3}x{4} fps={5:0.###} vcodec=\"{6}\" vbr={7:0} acodec=\"{8}\" ch={9} sr={10} abr={11:0} tracks={12}",
                mi.FileFormat, fileSize, dur, mi.Width, mi.Height, mi.Fps, mi.VideoCodec, mi.VideoBitrate, mi.AudioCodec, mi.AudioChannels, mi.AudioSampleRate, mi.AudioBitrate, _audioTracks.Count);
            if (mi.Width > 0 && mi.Height > 0) AddInfoRow("画面分辨率", mi.Width + " × " + mi.Height);
            if (mi.Fps > 0) AddInfoRow("帧率", FormatFps(mi.Fps));
            if (!string.IsNullOrEmpty(mi.VideoCodec)) AddInfoRow("视频编码", CodecLabel(mi.VideoCodec));
            if (mi.VideoBitrate > 0) AddInfoRow("视频码率", FormatBitrate(mi.VideoBitrate));
            else if (mi.Width > 0 && dur > 0.05 && fileSize > 0)
            {
                // 部分封装（如 MP4）mpv 不直接提供视频码率：用总码率减去音频码率估算
                double est = fileSize * 8.0 / dur - (mi.AudioBitrate > 0 ? mi.AudioBitrate : 0);
                if (est > 0) AddInfoRow("视频码率", "≈ " + FormatBitrate(est) + "（估算）");
            }
            if (!string.IsNullOrEmpty(mi.AudioCodec)) AddInfoRow("音频编码", CodecLabel(mi.AudioCodec));
            string ap = AudioParamsLabel(mi);
            if (ap.Length > 0) AddInfoRow("音频参数", ap);
            if (dur > 0.05 && fileSize > 0) AddInfoRow("总码率", FormatBitrate(fileSize * 8.0 / dur));
            if (_audioTracks.Count > 0) AddInfoRow("音轨", _audioTracks.Count + " 条");
        }

        private void SetAudioPanelOpen(bool open)
        {
            if (_audioPanelOpen == open) return;
            if (open && _subPanelOpen) SetSubPanelOpen(false);
            if (open && _infoPanelOpen) SetInfoPanelOpen(false);
            _audioPanelOpen = open;
            _audioPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (_audioBtn != null) _audioBtn.SetActive(open);
            if (open) RefreshAudioUi();
            NoteActivity();
            Diag.Log("AUDIO_PANEL open={0}", open ? 1 : 0);
        }

        private static string AudioLangName(string lang)
        {
            if (string.IsNullOrEmpty(lang)) return "";
            string c = lang.Trim().ToLowerInvariant();
            int cut = c.IndexOfAny(new char[] { '-', '_' });
            if (cut > 0) c = c.Substring(0, cut);
            switch (c)
            {
                case "chi": case "zho": case "zh": case "cmn": case "chs": case "cht": return "中文";
                case "yue": case "can": return "粤语";
                case "eng": case "en": return "英语";
                case "jpn": case "ja": return "日语";
                case "kor": case "ko": return "韩语";
                case "fra": case "fre": case "fr": return "法语";
                case "deu": case "ger": case "de": return "德语";
                case "spa": case "es": return "西班牙语";
                case "rus": case "ru": return "俄语";
                case "ita": case "it": return "意大利语";
                case "por": case "pt": return "葡萄牙语";
                case "tha": case "th": return "泰语";
                case "ara": case "ar": return "阿拉伯语";
                case "hin": case "hi": return "印地语";
                case "vie": case "vi": return "越南语";
                case "nld": case "dut": case "nl": return "荷兰语";
                case "pol": case "pl": return "波兰语";
                case "tur": case "tr": return "土耳其语";
                case "und": case "zxx": case "mis": return "";
            }
            return c.ToUpperInvariant();
        }

        private static string AudioTrackName(MpvEngine.AudioTrack t, int ordinal)
        {
            string title = t != null && t.Title != null ? t.Title.Trim() : "";
            string lang = t != null ? AudioLangName(t.Lang) : "";
            if (title.Length > 0) return title;
            if (lang.Length > 0) return lang;
            return "音轨 " + ordinal;
        }

        private static string AudioTrackDetail(MpvEngine.AudioTrack t)
        {
            List<string> parts = new List<string>();
            if (!string.IsNullOrEmpty(t.Lang)) parts.Add(t.Lang.Trim());
            if (!string.IsNullOrEmpty(t.Codec)) parts.Add(t.Codec.Trim());
            if (t.Channels > 0)
            {
                if (t.Channels == 1) parts.Add("单声道");
                else if (t.Channels == 2) parts.Add("立体声");
                else if (t.Channels == 6) parts.Add("5.1 声道");
                else if (t.Channels == 8) parts.Add("7.1 声道");
                else parts.Add(t.Channels + " 声道");
            }
            if (t.IsDefault) parts.Add("默认");
            return string.Join(" · ", parts.ToArray());
        }

        private Border BuildAudioRow(string title, string detail, bool active, int trackId, string tip)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(9);
            b.Padding = new Thickness(10, 6, 10, 7);
            b.Margin = new Thickness(0, 5, 0, 0);
            b.Background = active ? Ui.AlphaBrush(Ui.ColAccent, 34) : Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            b.ToolTip = tip;
            ToolTipService.SetInitialShowDelay(b, 500);

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel texts = new StackPanel();
            TextBlock tt = new TextBlock();
            tt.Text = title;
            tt.FontSize = 12.2;
            tt.Foreground = active ? Ui.BrAccent : Ui.BrText;
            tt.TextTrimming = TextTrimming.CharacterEllipsis;
            TextOptions.SetTextFormattingMode(tt, TextFormattingMode.Display);
            texts.Children.Add(tt);
            if (!string.IsNullOrEmpty(detail))
            {
                TextBlock dt = new TextBlock();
                dt.Text = detail;
                dt.FontSize = 10.4;
                dt.Foreground = Ui.BrText3;
                dt.Margin = new Thickness(0, 2, 0, 0);
                dt.TextTrimming = TextTrimming.CharacterEllipsis;
                TextOptions.SetTextFormattingMode(dt, TextFormattingMode.Display);
                texts.Children.Add(dt);
            }
            Grid.SetColumn(texts, 0);
            g.Children.Add(texts);

            if (active)
            {
                TextBlock cur = new TextBlock();
                cur.Text = "当前";
                cur.FontSize = 10.6;
                cur.Foreground = Ui.BrAccent;
                cur.VerticalAlignment = VerticalAlignment.Center;
                cur.Margin = new Thickness(8, 0, 0, 0);
                TextOptions.SetTextFormattingMode(cur, TextFormattingMode.Display);
                Grid.SetColumn(cur, 1);
                g.Children.Add(cur);
            }
            b.Child = g;

            int id = trackId;
            bool isActive = active;
            b.MouseEnter += delegate { if (!isActive) b.Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)); };
            b.MouseLeave += delegate { if (!isActive) b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += delegate { SelectAudioTrack(id); };
            return b;
        }

        private void RefreshAudioUi()
        {
            if (_audioBtn != null)
            {
                bool show = _audioTracks.Count > 1;
                _audioBtn.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (!show && _audioPanelOpen) SetAudioPanelOpen(false);
            }
            if (_audioListPanel == null) return;
            _audioListPanel.Children.Clear();
            bool auto = _audioTrackChoice < 0;
            _audioListPanel.Children.Add(BuildAudioRow("自动（文件默认配音）", _audioTracks.Count > 0 ? "使用文件内置的默认语言音轨" : "当前文件没有可切换的音轨", auto, -1, "恢复使用文件默认音轨"));
            for (int i = 0; i < _audioTracks.Count; i++)
            {
                MpvEngine.AudioTrack t = _audioTracks[i];
                bool sel = !auto && _audioTrackChoice == t.Id;
                string title = "音轨 " + (i + 1) + " · " + AudioTrackName(t, i + 1);
                _audioListPanel.Children.Add(BuildAudioRow(title, AudioTrackDetail(t), sel, t.Id, title));
            }
        }

        private void ResetAudioTracks()
        {
            _audioTrackChoice = -1;
            _audioTracks.Clear();
            RefreshAudioUi();
        }

        private void RefreshAudioTracksFromEngine()
        {
            _audioTracks.Clear();
            if (_mpv != null && _mpvReady && _mediaReady && !_isImage)
            {
                try { _audioTracks.AddRange(_mpv.GetAudioTracks()); } catch { }
            }
            if (_audioTracks.Count <= 1) _audioTrackChoice = -1;
            RefreshAudioUi();
            if (_audioTracks.Count > 0)
            {
                string s = "";
                for (int i = 0; i < _audioTracks.Count; i++)
                {
                    MpvEngine.AudioTrack t = _audioTracks[i];
                    if (i > 0) s += " | ";
                    s += t.Id + ":" + AudioTrackName(t, i + 1) + (t.IsSelected ? "*" : "");
                }
                Diag.Log("AUDIO_TRACKS count={0} list=\"{1}\"", _audioTracks.Count, s);
            }
        }

        private void SelectAudioTrack(int trackId)
        {
            if (_mpv == null || !_mpvReady || _isImage) return;
            string name;
            int rc;
            if (trackId <= 0)
            {
                _audioTrackChoice = -1;
                rc = _mpv.SetAudioTrack("auto");
                name = "自动（默认配音）";
            }
            else
            {
                _audioTrackChoice = trackId;
                rc = _mpv.SetAudioTrack(trackId.ToString());
                int ord = 1;
                MpvEngine.AudioTrack found = null;
                for (int i = 0; i < _audioTracks.Count; i++)
                {
                    if (_audioTracks[i].Id == trackId) { ord = i + 1; found = _audioTracks[i]; break; }
                }
                name = "音轨 " + ord + " · " + AudioTrackName(found, ord);
            }
            RefreshAudioUi();
            ShowHud("已切换：" + name, 1700);
            NoteActivity();
            Diag.Log("AUDIO_TRACK id={0} name=\"{1}\" rc={2}", trackId <= 0 ? 0 : trackId, name, rc);
        }

        // ---------- 字幕逻辑 ----------

        private void SetSubPanelOpen(bool open)
        {
            if (_subPanelOpen == open) return;
            if (open && _audioPanelOpen) SetAudioPanelOpen(false);
            if (open && _infoPanelOpen) SetInfoPanelOpen(false);
            _subPanelOpen = open;
            _subPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (_subBtn != null) _subBtn.SetActive(open);
            NoteActivity();
            Diag.Log("SUB_PANEL open={0}", open ? 1 : 0);
        }

        private static bool SamePath(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && a.Equals(b, StringComparison.OrdinalIgnoreCase);
        }

        private void AutoLoadSubtitles(MediaItem it)
        {
            _subA = null;
            _subB = null;
            if (it != null && it.Kind == MediaKind.Video)
            {
                List<string> found = SubtitleLoader.FindSameName(it.Path, 2);
                foreach (string f in found)
                {
                    SubtitleTrack tr;
                    string err;
                    if (!SubtitleLoader.TryLoad(f, out tr, out err))
                    {
                        Diag.Log("SUB_AUTO_FAIL file=\"{0}\" err=\"{1}\"", f, err);
                        continue;
                    }
                    if (_subA == null) _subA = tr;
                    else if (_subB == null) _subB = tr;
                    Diag.Log("SUB_AUTO group={0} file=\"{1}\" cues={2}", _subB == tr ? 2 : 1, tr.FileName, tr.Cues.Count);
                }
            }
            RefreshSubtitleUi();
        }

        private void RefreshSubtitleUi()
        {
            if (_subView == null) return;
            _subView.Configure(_subA, _subB);
            _subView.SetEnabled(_subEnabled);
            if (_subName1 != null)
            {
                _subName1.Text = _subA != null ? _subA.FileName : "未载入";
                _subName1.ToolTip = _subA != null ? _subA.Path + "（" + _subA.Cues.Count + " 条）" : null;
                _subName1.Foreground = _subA != null ? Ui.BrText : Ui.BrText3;
            }
            if (_subName2 != null)
            {
                _subName2.Text = _subB != null ? _subB.FileName : "未载入";
                _subName2.ToolTip = _subB != null ? _subB.Path + "（" + _subB.Cues.Count + " 条）" : null;
                _subName2.Foreground = _subB != null ? Ui.BrText : Ui.BrText3;
            }
            if (_subToggleBtn != null)
            {
                _subToggleBtn.Label = _subEnabled ? "字幕：开" : "字幕：关";
                _subToggleBtn.Accent = _subEnabled;
                _subToggleBtn.InvalidateVisual();
            }
            ApplyHudPlacement();
        }

        private void ToggleSubtitlesEnabled()
        {
            _subEnabled = !_subEnabled;
            RefreshSubtitleUi();
            ShowHud(_subEnabled ? "字幕：开" : "字幕：关", 900, false);
            NoteActivity();
            Diag.Log("SUB_TOGGLE on={0}", _subEnabled ? 1 : 0);
        }

        private void PickSubtitleFile(int group)
        {
            MediaItem it = CurrentItem;
            if (it == null || it.Kind != MediaKind.Video || _isImage)
            {
                ShowHud("字幕只用于视频文件，请先打开一个视频", 1500, false);
                return;
            }
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "载入字幕 " + group;
            dlg.Multiselect = false;
            dlg.CheckFileExists = true;
            dlg.Filter = "字幕文件|*.srt;*.ass;*.ssa;*.vtt|所有文件|*.*";
            try { dlg.InitialDirectory = Path.GetDirectoryName(it.Path); } catch { }
            bool? ok = dlg.ShowDialog(this);
            NoteActivity();
            if (ok == true && !string.IsNullOrEmpty(dlg.FileName))
            {
                LoadSubtitleForGroup(group, dlg.FileName, true);
            }
        }

        private void LoadSubtitleForGroup(int group, string path, bool manual)
        {
            SubtitleTrack tr;
            string err;
            if (!SubtitleLoader.TryLoad(path, out tr, out err))
            {
                ShowHud("载入字幕失败：" + (err ?? "无法解析"), 2000, true);
                Diag.Log("SUB_LOAD_FAIL group={0} file=\"{1}\" err=\"{2}\"", group, path, err);
                return;
            }
            if (group == 1)
            {
                if (_subB != null && SamePath(_subB.Path, path)) { ShowHud("这份字幕已经在「字幕 2」里了", 1400, false); return; }
                _subA = tr;
            }
            else
            {
                if (_subA != null && SamePath(_subA.Path, path)) { ShowHud("这份字幕已经在「字幕 1」里了", 1400, false); return; }
                _subB = tr;
            }
            if (!_subEnabled) _subEnabled = true;
            RefreshSubtitleUi();
            ShowHud("已载入字幕 " + group + "：" + tr.FileName, 1400, false);
            NoteActivity();
            Diag.Log("SUB_LOAD group={0} file=\"{1}\" cues={2} manual={3}", group, tr.FileName, tr.Cues.Count, manual ? 1 : 0);
        }

        private void ClearSubtitleGroup(int group)
        {
            bool had = group == 1 ? _subA != null : _subB != null;
            if (group == 1) _subA = null; else _subB = null;
            RefreshSubtitleUi();
            if (had) { ShowHud("已清除字幕 " + group, 1000, false); Diag.Log("SUB_CLEAR group={0}", group); }
            NoteActivity();
        }

        // 每帧刷新：仅视频 + 已载入字幕 + 字幕开关打开 + 已就绪时显示
        // 字幕自绘层当前是否参与显示（视频 + 已启用 + 至少载入了一组字幕）
        private bool SubtitleOverlayActive()
        {
            return _subEnabled && _mediaReady && !_isImage && !_audioModeActive && !_errorShown && !_isLoadingMedia &&
                   CurrentItem != null && CurrentItem.Kind == MediaKind.Video && _items.Count > 0 && (_subA != null || _subB != null);
        }

        // HUD 提示条位置：有字幕时移到顶部居中（避免压在字幕上）；否则保持底部居中（列表展开时避开列表）
        private void ApplyHudPlacement()
        {
            if (_hud == null) return;
            if (SubtitleOverlayActive())
            {
                _hud.VerticalAlignment = VerticalAlignment.Top;
                _hud.Margin = new Thickness(0, 62, 0, 0);
                return;
            }
            _hud.VerticalAlignment = VerticalAlignment.Bottom;
            bool has = _items.Count > 0;
            bool playlistVisible = has && _playlistRequested && _chromeVisible;
            bool reserve = playlistVisible && !_isFullscreen;
            int hudRight = playlistVisible ? (reserve ? (int)StageReserve : 336) : 0;
            _hud.Margin = new Thickness(0, 0, hudRight, 108);
        }

        private void UpdateSubtitles(double pos)
        {
            if (_subView == null) return;
            bool show = SubtitleOverlayActive();
            _subView.Update(show ? pos : -1, show);
        }

        private void BuildErrorPanel()
        {
            _errorPanel = new Border();
            _errorPanel.HorizontalAlignment = HorizontalAlignment.Center;
            _errorPanel.VerticalAlignment = VerticalAlignment.Center;
            _errorPanel.Background = new SolidColorBrush(Color.FromArgb(244, 24, 29, 37));
            _errorPanel.BorderBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
            _errorPanel.BorderThickness = new Thickness(1);
            _errorPanel.CornerRadius = new CornerRadius(16);
            _errorPanel.Padding = new Thickness(30, 26, 30, 26);
            _errorPanel.MaxWidth = 460;
            _errorPanel.Visibility = Visibility.Collapsed;
            DropShadowEffect sh = new DropShadowEffect();
            sh.BlurRadius = 30; sh.ShadowDepth = 8; sh.Direction = 270; sh.Color = Colors.Black; sh.Opacity = 0.5;
            _errorPanel.Effect = sh;
            _stage.Children.Add(_errorPanel);

            StackPanel sp = new StackPanel();
            sp.HorizontalAlignment = HorizontalAlignment.Center;
            _errorPanel.Child = sp;

            Border icon = new Border();
            icon.Width = 48; icon.Height = 48;
            icon.CornerRadius = new CornerRadius(24);
            icon.Background = Ui.AlphaBrush(Ui.ColDanger, 30);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 0, 14);
            TextBlock excl = new TextBlock();
            excl.Text = "!";
            excl.FontSize = 26;
            excl.FontWeight = FontWeights.Bold;
            excl.Foreground = Ui.BrDanger;
            excl.HorizontalAlignment = HorizontalAlignment.Center;
            excl.VerticalAlignment = VerticalAlignment.Center;
            excl.Margin = new Thickness(0, -3, 0, 0);
            icon.Child = excl;
            sp.Children.Add(icon);

            TextBlock title = new TextBlock();
            title.Text = "无法播放此文件";
            title.FontSize = 17.5;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Ui.BrText;
            title.HorizontalAlignment = HorizontalAlignment.Center;
            TextOptions.SetTextFormattingMode(title, TextFormattingMode.Display);
            sp.Children.Add(title);

            _errorFileText = new TextBlock();
            _errorFileText.FontSize = 12.5;
            _errorFileText.Foreground = Ui.BrText2;
            _errorFileText.HorizontalAlignment = HorizontalAlignment.Center;
            _errorFileText.TextAlignment = TextAlignment.Center;
            _errorFileText.TextTrimming = TextTrimming.CharacterEllipsis;
            _errorFileText.MaxWidth = 380;
            _errorFileText.Margin = new Thickness(0, 8, 0, 0);
            TextOptions.SetTextFormattingMode(_errorFileText, TextFormattingMode.Display);
            sp.Children.Add(_errorFileText);

            _errorDetailText = new TextBlock();
            _errorDetailText.FontSize = 11.5;
            _errorDetailText.Foreground = Ui.BrText3;
            _errorDetailText.HorizontalAlignment = HorizontalAlignment.Center;
            _errorDetailText.TextAlignment = TextAlignment.Center;
            _errorDetailText.TextWrapping = TextWrapping.Wrap;
            _errorDetailText.MaxWidth = 380;
            _errorDetailText.Margin = new Thickness(0, 8, 0, 0);
            _errorDetailText.LineHeight = 18;
            TextOptions.SetTextFormattingMode(_errorDetailText, TextFormattingMode.Display);
            sp.Children.Add(_errorDetailText);

            PillButton choose = new PillButton("选择其他文件", true, 36, 12.5);
            choose.Accent = true;
            choose.IconGlyph = Glyph.Folder;
            choose.HorizontalAlignment = HorizontalAlignment.Center;
            choose.Margin = new Thickness(0, 18, 0, 0);
            choose.Click += delegate { OpenFileDialog(); };
            sp.Children.Add(choose);
        }

        private void BuildHud()
        {
            _hud = new Border();
            _hud.HorizontalAlignment = HorizontalAlignment.Center;
            _hud.VerticalAlignment = VerticalAlignment.Bottom;
            _hud.Margin = new Thickness(0, 0, 0, 108);
            _hud.Background = new SolidColorBrush(Color.FromArgb(236, 26, 31, 39));
            _hud.BorderBrush = new SolidColorBrush(Color.FromArgb(44, 255, 255, 255));
            _hud.BorderThickness = new Thickness(1);
            _hud.CornerRadius = new CornerRadius(21);
            _hud.Padding = new Thickness(16, 8, 18, 9);
            _hud.IsHitTestVisible = false;
            _hud.Opacity = 0;
            _hud.Visibility = Visibility.Collapsed;
            _root.Children.Add(_hud);

            StackPanel sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;
            sp.VerticalAlignment = VerticalAlignment.Center;
            _hudDot = new System.Windows.Shapes.Ellipse();
            _hudDot.Width = 6; _hudDot.Height = 6;
            _hudDot.Fill = Ui.BrAccent;
            _hudDot.VerticalAlignment = VerticalAlignment.Center;
            _hudDot.Margin = new Thickness(0, 1, 8, 0);
            _hudText = new TextBlock();
            _hudText.FontSize = 12.8;
            _hudText.Foreground = Ui.BrText;
            _hudText.VerticalAlignment = VerticalAlignment.Center;
            _hudText.TextTrimming = TextTrimming.CharacterEllipsis;
            _hudText.MaxWidth = 560;
            _hudText.TextAlignment = TextAlignment.Center;
            TextOptions.SetTextFormattingMode(_hudText, TextFormattingMode.Display);
            sp.Children.Add(_hudDot);
            sp.Children.Add(_hudText);
            _hud.Child = sp;
        }

        // ============================ 状态与布局刷新 ============================

        private void ApplyModeButtons()
        {
            for (int i = 0; i < _modeButtons.Count; i++) _modeButtons[i].SetActive(_modeButtons[i].Mode == _mode);
        }

        private void UpdatePlaylistVisibility()
        {
            bool has = _items.Count > 0;
            bool playlistVisible = has && _playlistRequested && _chromeVisible;
            _playlistPanel.Visibility = playlistVisible ? Visibility.Visible : Visibility.Collapsed;
            _playlistPanel.Width = PlaylistW;
            _playlistPanel.Margin = _isFullscreen ? new Thickness(0, 64, 16, 108) : new Thickness(0, 58, 10, 98);
            bool reserve = playlistVisible && !_isFullscreen;
            _stage.Margin = new Thickness(0, 0, reserve ? StageReserve : 0, 0);
            int hudRight = playlistVisible ? (reserve ? (int)StageReserve : 336) : 0;
            _hud.Margin = new Thickness(0, 0, hudRight, 108);
            ApplyHudPlacement();
            _playlistBtn.SetActive(_playlistRequested && has);
            _fullscreenBtn.SetActive(_isFullscreen);
            _fullscreenBtn.SetGlyph(_isFullscreen ? Glyph.ExitFullscreen : Glyph.Fullscreen);
            _maxBtn.SetGlyph(_isMaximized || _isFullscreen ? Glyph.Restore : Glyph.Maximize);
            _maxBtn.ToolTip = _isFullscreen ? "退出全屏" : (_isMaximized ? "还原" : "最大化");
        }

        private void UpdatePresenceUi()
        {
            bool has = _items.Count > 0;
            _dropStage.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            _bottomBar.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            _indexChip.Visibility = has && _currentIndex >= 0 ? Visibility.Visible : Visibility.Collapsed;
            _formatChip.Visibility = has && _currentIndex >= 0 ? Visibility.Visible : Visibility.Collapsed;

            if (!has)
            {
                if (_infoPanelOpen) SetInfoPanelOpen(false);
                _titleText.Text = "PurePlay";
                _titleText.FontSize = 14.5;
                _titleText.FontWeight = FontWeights.SemiBold;
                _titleText.ToolTip = "PurePlay 轻量媒体播放器";
                _imageView.BeginAnimation(OpacityProperty, null);
                _imageView.Visibility = Visibility.Collapsed;
                _imageView.Source = null;
                _audioStage.Visibility = Visibility.Collapsed;
                _audioModeActive = false;
                _errorPanel.Visibility = Visibility.Collapsed;
                _errorShown = false;
                _lockAspect = 0;
                _contentAspect = 0;
                _contentPxW = 0;
                _contentPxH = 0;
                _isImage = false;
                _mediaReady = false;
                _isLoadingMedia = false;
                _isPlaying = false;
                _currentIndex = -1;
                _seekBar.Enabled = false;
                _seekBar.SetRatio(0);
                _curTime.Text = "00:00";
                _totalTime.Text = "00:00";
                _playBtn.SetGlyph(Glyph.Play);
                _chromeVisible = true;
                _chrome.BeginAnimation(OpacityProperty, null);
                _chrome.Opacity = 1;
                _chrome.IsHitTestVisible = true;
                Mouse.OverrideCursor = null;
                RefreshStageMode();
            }
            _playlistCountText.Text = _items.Count + " 项";
            _playlistView.Items = _items;
            _playlistView.NotifyItemsChanged();
            UpdatePlaylistVisibility();
        }

        private void UpdateTitleUi(MediaItem it, int idx)
        {
            _titleText.Text = it.FileName;
            _titleText.FontSize = 13.5;
            _titleText.FontWeight = FontWeights.Medium;
            _titleText.ToolTip = it.Path;
            _indexChipText.Text = (idx + 1) + " / " + _items.Count;
            Color kc = Ui.KindColor(it.Kind);
            _formatChipText.Text = it.Extension;
            _formatChipText.Foreground = new SolidColorBrush(kc);
            _formatChip.Background = Ui.AlphaBrush(kc, 26);
            _formatChip.BorderBrush = Ui.AlphaBrush(kc, 62);
            _indexChip.Visibility = Visibility.Visible;
            _formatChip.Visibility = Visibility.Visible;
        }

        private void UpdatePlayButton()
        {
            _playBtn.SetGlyph(_isPlaying ? Glyph.Pause : Glyph.Play);
            _playlistView.InvalidatePlayState();
        }

        // ============================ Chrome 显隐与鼠标空闲 ============================

        private void NoteActivity()
        {
            _lastActivityMs = NowMs();
        }

        private bool IsUserBusy()
        {
            return _seeking || _windowDragging || _dragOver || _seekBar.IsDragging || _volumeBar.IsDragging || _playlistView.IsMenuOpen || _contextMenuOpen || _subPanelOpen || _audioPanelOpen || _infoPanelOpen;
        }

        private void ShowChrome(bool resetActivity)
        {
            if (resetActivity) NoteActivity();
            bool was = _chromeVisible;
            _chromeVisible = true;
            _chrome.IsHitTestVisible = true;
            Mouse.OverrideCursor = null;
            _chrome.BeginAnimation(OpacityProperty, null);
            if (_subView != null) _subView.SetBottomPad(104);
            if (_items.Count > 0) UpdatePlaylistVisibility();
            double from = _chrome.Opacity;
            if (!was || from < 0.999)
            {
                if (from > 0.999) from = 0;
                DoubleAnimation anim = new DoubleAnimation(from, 1.0, TimeSpan.FromMilliseconds(150));
                anim.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                anim.FillBehavior = FillBehavior.Stop;
                _chrome.Opacity = 1;
                _chrome.BeginAnimation(OpacityProperty, anim);
                Diag.Log("CHROME visible=1");
            }
        }

        private void HideChrome()
        {
            if (!_chromeVisible || _items.Count == 0) return;
            _chromeVisible = false;
            _chrome.IsHitTestVisible = false;
            POINT cp;
            if (Native.TryGetCursorPos(out cp)) { _hideCursorX = cp.X; _hideCursorY = cp.Y; }
            Mouse.OverrideCursor = Cursors.None;
            double from = _chrome.Opacity;
            if (from < 0.001) from = 1;
            DoubleAnimation anim = new DoubleAnimation(from, 0.0, TimeSpan.FromMilliseconds(180));
            anim.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn };
            anim.FillBehavior = FillBehavior.Stop;
            anim.Completed += delegate
            {
                if (!_chromeVisible)
                {
                    _chrome.BeginAnimation(OpacityProperty, null);
                    _chrome.Opacity = 0;
                    _playlistPanel.Visibility = Visibility.Collapsed;
                    _stage.Margin = new Thickness(0);
                    ApplyHudPlacement();
                    if (_subView != null) _subView.SetBottomPad(46);
                }
            };
            _chrome.Opacity = 0;
            _chrome.BeginAnimation(OpacityProperty, anim);
            Diag.Log("CHROME visible=0");
        }

        // ============================ 提示条 HUD ============================

        private void ShowHud(string text, int durationMs, bool error = false)
        {
            _hudSeq++;
            int seq = _hudSeq;
            _hudTimer.Stop();
            _hudText.Text = text;
            _hudText.Foreground = error ? new SolidColorBrush(Color.FromRgb(255, 186, 178)) : Ui.BrText;
            _hudDot.Fill = error ? Ui.BrDanger : Ui.BrAccent;
            ApplyHudPlacement();
            _hud.Visibility = Visibility.Visible;
            _hud.BeginAnimation(OpacityProperty, null);
            _hud.Opacity = 1;
            _hudTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(200, durationMs));
            _hudTimer.Tag = seq;
            _hudTimer.Start();
        }

        private void OnHudTimerTick(object sender, EventArgs e)
        {
            _hudTimer.Stop();
            int seq = _hudTimer.Tag is int ? (int)_hudTimer.Tag : -1;
            DoubleAnimation fade = new DoubleAnimation(_hud.Opacity, 0.0, TimeSpan.FromMilliseconds(220));
            fade.FillBehavior = FillBehavior.Stop;
            fade.Completed += delegate
            {
                if (seq == _hudSeq)
                {
                    _hud.BeginAnimation(OpacityProperty, null);
                    _hud.Opacity = 0;
                    _hud.Visibility = Visibility.Collapsed;
                }
            };
            _hud.Opacity = 0;
            _hud.BeginAnimation(OpacityProperty, fade);
        }

        // ============================ 文件导入（拖放 / 对话框 / 命令行） ============================

        private List<MediaItem> ExpandPaths(IList<string> raw, out int skipped)
        {
            List<MediaItem> result = new List<MediaItem>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            skipped = 0;
            foreach (string rp in raw)
            {
                if (string.IsNullOrEmpty(rp)) continue;
                string p = rp.Trim().Trim('"');
                try
                {
                    if (Directory.Exists(p))
                    {
                        List<string> files = new List<string>(Directory.GetFiles(p, "*", SearchOption.TopDirectoryOnly));
                        files.Sort(delegate(string a, string b) { return new Native.NaturalComparer().Compare(System.IO.Path.GetFileName(a), System.IO.Path.GetFileName(b)); });
                        foreach (string f in files)
                        {
                            string ext = System.IO.Path.GetExtension(f);
                            if (!MediaCatalog.IsSupportedExtension(ext)) { skipped++; continue; }
                            string full = System.IO.Path.GetFullPath(f);
                            if (seen.Add(full)) result.Add(new MediaItem(full));
                        }
                    }
                    else if (File.Exists(p))
                    {
                        string ext = System.IO.Path.GetExtension(p);
                        if (!MediaCatalog.IsSupportedExtension(ext)) { skipped++; continue; }
                        string full = System.IO.Path.GetFullPath(p);
                        if (seen.Add(full)) result.Add(new MediaItem(full));
                    }
                    else
                    {
                        skipped++;
                    }
                }
                catch { skipped++; }
            }
            return result;
        }

        private void IngestFiles(IList<string> rawPaths, bool fromDrop, bool appendToPlaylist = false)
        {
            if (rawPaths == null || rawPaths.Count == 0) return;
            int skipped;
            List<MediaItem> batch = ExpandPaths(rawPaths, out skipped);
            Diag.Log("INGEST request raw={0} parsed={1} skipped={2} fromDrop={3} existing={4}", rawPaths.Count, batch.Count, skipped, fromDrop ? 1 : 0, _items.Count);
            if (batch.Count == 0)
            {
                ShowHud("未找到可播放的媒体文件", 1700, true);
                return;
            }

            // 追加模式：仅当把文件拖到播放列表上方时，把新文件加到列表末尾（去重），不影响正在播放的内容
            if (appendToPlaylist && _items.Count > 0)
            {
                HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (MediaItem it in _items) existing.Add(it.Path);
                int added = 0, dup = 0;
                foreach (MediaItem it in batch)
                {
                    if (existing.Add(it.Path)) { _items.Add(it); added++; }
                    else dup++;
                }
                if (added == 0)
                {
                    ShowHud("所选文件已在播放列表中", 1400);
                    Diag.Log("INGEST mode=append added=0 dup={0}", dup);
                    return;
                }
                _chromeVisible = true;
                _chrome.IsHitTestVisible = true;
                _chrome.BeginAnimation(OpacityProperty, null);
                _chrome.Opacity = 1;
                Mouse.OverrideCursor = null;
                UpdatePlaylistVisibility();
                _playlistCountText.Text = _items.Count + " 项";
                if (_currentIndex >= 0) _indexChipText.Text = (_currentIndex + 1) + " / " + _items.Count;
                _playlistView.NotifyItemsChanged();
                if (_currentIndex >= 0) _playlistView.EnsureVisible(_currentIndex);
                NoteActivity();
                string msg = "已加入待播：" + added + " 项";
                if (dup > 0) msg += "（跳过 " + dup + " 个重复项）";
                ShowHud(msg, 1600);
                Diag.Log("INGEST mode=append added={0} dup={1} total={2}", added, dup, _items.Count);
                return;
            }

            // 替换模式：拖到窗口其他位置 / 打开文件对话框 / 启动参数 —— 清空原播放列表，用新文件重建并立即播放第一个
            // 播放列表的打开/关闭保持“上次状态”（_playlistRequested 不在这里改动）
            _failTimer.Stop();
            _loadToken++;
            _suppressMediaEvents = true;
            StopEngine();
            _suppressMediaEvents = false;
            _items.Clear();
            _items.AddRange(batch);
            _shuffleHistory.Clear();
            _consecutiveFailures = 0;
            _chromeVisible = true;
            _chrome.BeginAnimation(OpacityProperty, null);
            _chrome.Opacity = 1;
            _chrome.IsHitTestVisible = true;
            Mouse.OverrideCursor = null;
            _playlistView.ScrollToTop();
            _playlistView.Items = _items;
            _playlistCountText.Text = _items.Count + " 项";
            UpdatePresenceUi();
            ShowChrome(false);
            if (skipped > 0) ShowHud("已跳过 " + skipped + " 个不支持的文件", 1600);
            Diag.Log("INGEST mode=replace count={0} skipped={1}", _items.Count, skipped);
            LoadIndex(0, true);
        }

        // 打开文件对话框的默认位置：系统“视频”文件夹（每次启动后打开文件都从这里开始）
        private static string DefaultOpenFolder()
        {
            try
            {
                string dir = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return DialogFolderFor(dir);
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(profile))
                {
                    dir = Path.Combine(profile, "Videos");
                    if (Directory.Exists(dir)) return DialogFolderFor(dir);
                }
            }
            catch { }
            return null;
        }

        // 文件对话框会把“视频”已知文件夹映射到视频库的默认保存位置；系统重定向后两者可能不一致，
        // 此时用目录联接指向真实“视频”文件夹，避免对话框跳到旧的空目录。
        private static string DialogFolderFor(string realDir)
        {
            string libDir = VideosLibrarySaveFolder();
            if (libDir == null || string.Equals(libDir.TrimEnd('\\'), realDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return realDir;
            try
            {
                string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PurePlay");
                Directory.CreateDirectory(root);
                string alias = Path.Combine(root, "视频");
                if (Directory.Exists(alias))
                {
                    if ((File.GetAttributes(alias) & FileAttributes.ReparsePoint) == 0) return realDir;
                    RunHidden("cmd.exe", "/c rmdir \"" + alias + "\"");
                }
                RunHidden("cmd.exe", "/c mklink /J \"" + alias + "\" \"" + realDir + "\"");
                return Directory.Exists(alias) ? alias : realDir;
            }
            catch { return realDir; }
        }

        private static string VideosLibrarySaveFolder()
        {
            try
            {
                string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Libraries\Videos.library-ms");
                if (!File.Exists(file)) return null;
                string xml = File.ReadAllText(file);
                int at = 0;
                while (true)
                {
                    int mark = xml.IndexOf("<isDefaultSaveLocation>true</isDefaultSaveLocation>", at, StringComparison.OrdinalIgnoreCase);
                    if (mark < 0) return null;
                    int end = xml.IndexOf("</searchConnectorDescription>", mark, StringComparison.OrdinalIgnoreCase);
                    int u0 = xml.IndexOf("<url>", mark, StringComparison.OrdinalIgnoreCase);
                    if (u0 < 0 || (end >= 0 && u0 > end)) { at = mark + 1; continue; }
                    int u1 = xml.IndexOf("</url>", u0, StringComparison.OrdinalIgnoreCase);
                    if (u1 < 0) return null;
                    string url = xml.Substring(u0 + 5, u1 - u0 - 5).Trim();
                    return url.StartsWith("knownfolder:", StringComparison.OrdinalIgnoreCase) ? null : url;
                }
            }
            catch { return null; }
        }

        private static void RunHidden(string exe, string args)
        {
            System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden;
            using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
            {
                if (p != null) p.WaitForExit(3000);
            }
        }

        private void OpenFileDialog()
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "选择媒体文件";
            dlg.Multiselect = true;
            dlg.CheckFileExists = true;
            string startDir = DefaultOpenFolder();
            if (startDir != null) dlg.InitialDirectory = startDir;
            dlg.Filter = "媒体文件|" + MediaCatalog.AllPatterns +
                         "|视频文件|" + MediaCatalog.VideoPatterns +
                         "|音频文件|" + MediaCatalog.AudioPatterns +
                         "|图片文件|" + MediaCatalog.ImagePatterns +
                         "|所有文件|*.*";
            bool? ok = dlg.ShowDialog(this);
            NoteActivity();
            if (ok == true && dlg.FileNames != null && dlg.FileNames.Length > 0)
            {
                IngestFiles(dlg.FileNames, false);
            }
        }

        private double _lastDragEnterLogMs = -10000;
        private OleDropTarget _oleTarget;

        // 原生 OLE 拖放回调（在 UI 线程上由 OLE 调用）
        // 播放列表面板在叠加层坐标系中的矩形（DIP）；面板不可见时返回 false
        private bool TryGetPlaylistRectDip(out Rect rect)
        {
            rect = Rect.Empty;
            try
            {
                if (_playlistPanel == null || _playlistPanel.Visibility != Visibility.Visible) return false;
                double w = _playlistPanel.ActualWidth, h = _playlistPanel.ActualHeight;
                if (w <= 1 || h <= 1) return false;
                GeneralTransform gt = _playlistPanel.TransformToAncestor(_root);
                Point p = gt.Transform(new Point(0, 0));
                rect = new Rect(p.X, p.Y, w, h);
                return true;
            }
            catch { return false; }
        }

        // 屏幕物理像素坐标是否落在播放列表上（OLE 的 pt 为屏幕像素；叠加层窗口与主窗口矩形完全重合）
        private bool IsPointOverPlaylistPx(int x, int y)
        {
            Rect rc;
            if (!TryGetPlaylistRectDip(out rc)) return false;
            RECT wr;
            if (!Native.TryGetWindowRect(_hwnd, out wr) || wr.Width < 8 || wr.Height < 8) return false;
            double rw = _root.ActualWidth, rh = _root.ActualHeight;
            if (rw < 8 || rh < 8) return false;
            double dx = (x - wr.Left) * rw / wr.Width;
            double dy = (y - wr.Top) * rh / wr.Height;
            return dx >= rc.X && dx <= rc.X + rc.Width && dy >= rc.Y && dy <= rc.Y + rc.Height;
        }

        // 更新拖放提示层：拖到播放列表上方时切换为“追加到末尾”样式
        private void UpdateDropOverlayMode(bool overPlaylist)
        {
            Rect rc = Rect.Empty;
            bool append = overPlaylist && _items.Count > 0 && TryGetPlaylistRectDip(out rc);
            bool changed = _dropOverlay.AppendMode != append;
            _dropOverlay.AppendMode = append;
            if (append) _dropOverlay.AppendRect = rc;
            if (changed) _dropOverlay.InvalidateVisual();
        }

        private void OnOleDragEnter()
        {
            if ((NowMs() - _lastDragEnterLogMs) > 400) { _lastDragEnterLogMs = NowMs(); Diag.Log("DRAGENTER"); }
            _dragOver = true;
            if (!_chromeVisible) ShowChrome(false);
            _dropOverlay.AppendMode = false;
            _dropOverlay.Visibility = Visibility.Visible;
            _dropOverlay.InvalidateVisual();
            NoteActivity();
        }

        private void OnOleDragOver(int x, int y)
        {
            UpdateDropOverlayMode(IsPointOverPlaylistPx(x, y));
        }

        private void OnOleDragLeave()
        {
            _dragOver = false;
            _dropOverlay.AppendMode = false;
            _dropOverlay.Visibility = Visibility.Collapsed;
            NoteActivity();
        }

        private void OnOleDrop(string[] files, int x, int y)
        {
            _dragOver = false;
            _dropOverlay.AppendMode = false;
            _dropOverlay.Visibility = Visibility.Collapsed;
            NoteActivity();
            try
            {
                if (files != null && files.Length > 0)
                {
                    bool intoList = _items.Count > 0 && IsPointOverPlaylistPx(x, y);
                    Diag.Log("DROP count={0} intoList={1}", files.Length, intoList ? 1 : 0);
                    IngestFiles(files, true, intoList);
                }
            }
            catch (Exception ex)
            {
                Diag.Log("DROP_ERROR {0}", ex.Message);
                ShowHud("拖入文件时出错，请重试", 1600, true);
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                _dragOver = true;
                if ((NowMs() - _lastDragEnterLogMs) > 400) { _lastDragEnterLogMs = NowMs(); Diag.Log("DRAGENTER"); }
                if (!_chromeVisible) ShowChrome(false);
                _dropOverlay.AppendMode = false;
                _dropOverlay.Visibility = Visibility.Visible;
                _dropOverlay.InvalidateVisual();
                NoteActivity();
            }
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private void OnDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                try { UpdateDropOverlayMode(IsPointOverPlaylistDip(e.GetPosition(_root))); } catch { }
            }
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private bool IsPointOverPlaylistDip(Point p)
        {
            Rect rc;
            if (!TryGetPlaylistRectDip(out rc)) return false;
            return rc.Contains(p);
        }

        private void OnDragLeave(object sender, DragEventArgs e)
        {
            _dragOver = false;
            _dropOverlay.AppendMode = false;
            _dropOverlay.Visibility = Visibility.Collapsed;
            NoteActivity();
            e.Handled = true;
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            _dragOver = false;
            _dropOverlay.AppendMode = false;
            _dropOverlay.Visibility = Visibility.Collapsed;
            NoteActivity();
            try
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0)
                    {
                        bool intoList = _items.Count > 0 && IsPointOverPlaylistDip(e.GetPosition(_root));
                        Diag.Log("DROP count={0} intoList={1}", files.Length, intoList ? 1 : 0);
                        IngestFiles(files, true, intoList);
                    }
                }
            }
            catch (Exception ex)
            {
                Diag.Log("DROP_ERROR {0}", ex.Message);
                ShowHud("拖入文件时出错，请重试", 1600, true);
            }
            e.Handled = true;
        }

        // ============================ 媒体加载与播放核心 ============================

        private void StopEngine()
        {
            if (_mpv != null && _mpvReady)
            {
                try { _mpv.Stop(); } catch { }
            }
        }

        private void StartLoadTransition()
        {
            _failTimer.Stop();
            _loadToken++;
            _suppressMediaEvents = true;
            StopEngine();
            _suppressMediaEvents = false;
            _isLoadingMedia = false;
            _mediaReady = false;
            _loadStartMs = NowMs();
            _isImage = false;
            _audioModeActive = false;
            ResetAudioTracks();
            UpdateVideoZoom();
            _isPlaying = false;
            _errorShown = false;
            _seeking = false;
            _endedToken = -1;
            _lockAspect = 0;
            _contentAspect = 0;
            _contentPxW = 0;
            _contentPxH = 0;
            _imageView.BeginAnimation(OpacityProperty, null);
            _imageView.Visibility = Visibility.Collapsed;
            _imageView.Opacity = 0;
            _imageView.Source = null;
            _audioStage.Visibility = Visibility.Collapsed;
            _errorPanel.Visibility = Visibility.Collapsed;
            _audioInfoKey = "";
            _seekBar.Enabled = false;
            _seekBar.SetRatio(0);
            _curTime.Text = "00:00";
            _totalTime.Text = "--:--";
            RefreshStageMode();
        }

        private void LoadIndex(int idx, bool autoplay)
        {
            if (idx < 0 || idx >= _items.Count) return;
            StartLoadTransition();
            int token = _loadToken;
            _currentIndex = idx;
            MediaItem it = _items[idx];
            _wasPlayingIntent = autoplay;
            _isPlaying = autoplay;
            _imageElapsed = 0;
            _imageDuration = Math.Max(1, _slideshowSeconds);
            _mediaDuration = 0;
            _lastKnownPos = 0;
            _audioInfoKey = "";
            _dropStage.Visibility = Visibility.Collapsed;
            UpdateTitleUi(it, idx);
            _playBtn.SetGlyph(_isPlaying ? Glyph.Pause : Glyph.Play);
            _playlistView.Items = _items;
            _playlistView.NotifyItemsChanged();
            _playlistView.EnsureVisible(idx);
            _playlistView.InvalidatePlayState();
            NoteActivity();
            AutoLoadSubtitles(it);
            if (_infoPanelOpen) RefreshInfoPanel();
            Diag.Log("LOAD idx={0} count={1} kind={2} name=\"{3}\" autoplay={4}", idx, _items.Count, it.Kind, it.FileName, autoplay ? 1 : 0);

            if (it.Kind == MediaKind.Image)
            {
                _isImage = true;
                LoadImageItem(it, token, autoplay);
                return;
            }

            _isImage = false;
            _isLoadingMedia = true;
            if (_mpv == null || !_mpvReady)
            {
                _isLoadingMedia = false;
                HandleLoadFailure(it, "播放引擎未就绪：" + (MpvEngine.LoadError ?? "无法加载 libmpv-2.dll"));
                return;
            }
            try
            {
                _mpvLastLog = "";
                _suppressMediaEvents = true;
                _mpv.SetAudioTrack("auto");
                _mpv.SetPause(!autoplay);
                ApplyVolumeToMedia();
                _mpv.LoadFile(it.Path);
                _suppressMediaEvents = false;
            }
            catch (Exception ex)
            {
                _suppressMediaEvents = false;
                _isLoadingMedia = false;
                HandleLoadFailure(it, ex.Message);
            }
        }

        // ---------- libmpv 事件与画面渲染 ----------

        private void OnMpvLog(string text)
        {
            string t = (text ?? "").Trim();
            if (t.Length == 0) return;
            t = t.Replace("\r", " ").Replace("\n", " ");
            _mpvLastLog = t;
            if (t.Length > 400) t = t.Substring(0, 400);
            Diag.Log("MPV_LOG {0}", t);
        }

        private void OnMpvFileLoaded()
        {
            if (_suppressMediaEvents || !_isLoadingMedia || _isImage) return;
            MediaItem it = CurrentItem;
            if (it == null) return;
            _isLoadingMedia = false;
            _mediaReady = true;
            _consecutiveFailures = 0;
            _errorShown = false;
            _errorPanel.Visibility = Visibility.Collapsed;

            double dur = _mpv.GetDuration();
            if (dur < 0) dur = 0;
            _mediaDuration = dur;
            it.Duration = dur;
            it.DurationKnown = dur > 0.05;
            _lastKnownPos = 0;

            int vw = 0, vh = 0;
            bool hasVideo = _mpv.TryGetVideoSize(out vw, out vh);
            _audioModeActive = !hasVideo;
            if (_audioModeActive)
            {
                _contentAspect = 0;
                _lockAspect = 0;
                _contentPxW = 0;
                _contentPxH = 0;
                _imageView.Visibility = Visibility.Collapsed;
                _audioStage.Visibility = Visibility.Visible;
                UpdateAudioInfo(true);
            }
            else
            {
                _contentAspect = vw / (double)vh;
                _contentPxW = vw;
                _contentPxH = vh;
                _lockAspect = _contentAspect;
                _audioStage.Visibility = Visibility.Collapsed;
                _imageView.Visibility = Visibility.Collapsed;
                FitWindowToContent(vw, vh);
            }
            RefreshStageMode();
            ApplyVolumeToMedia();
            _isPlaying = _wasPlayingIntent;
            _mpv.SetPause(!_isPlaying);
            _seekBar.Enabled = _mediaDuration > 0.05;
            _totalTime.Text = _mediaDuration > 0.05 ? FormatUtil.Time(_mediaDuration) : "--:--";
            _playBtn.SetGlyph(_isPlaying ? Glyph.Pause : Glyph.Play);
            _playlistView.InvalidateVisual();
            UpdateAudioInfo(true);
            UpdateProgressUi(true);
            NoteActivity();
            RefreshAudioTracksFromEngine();
            UpdateVideoZoom();
            if (_infoPanelOpen) RefreshInfoPanel();
            Diag.Log("OPENED idx={0} kind={1} engine=mpv dur={2:0.00} video={3}x{4} audioMode={5} playing={6} aspect={7:0.000} win={8:0.0}x{9:0.0}", _currentIndex, it.Kind, _mediaDuration, vw, vh, _audioModeActive ? 1 : 0, _isPlaying ? 1 : 0, _contentAspect, Width, Height);
        }

        private void OnMpvEndFile(int reason, int error)
        {
            if (_suppressMediaEvents || _isImage) return;
            if (reason == MpvEngine.END_REASON_STOP || reason == MpvEngine.END_REASON_QUIT) return;
            if (reason == MpvEngine.END_REASON_EOF)
            {
                if (_isLoadingMedia || !_mediaReady) return; // 切换文件时旧文件结束的通知，忽略
                if (_endedToken == _loadToken) return;
                _endedToken = _loadToken;
                Diag.Log("ENDED idx={0} mode={1}", _currentIndex, _mode);
                HandleNaturalEnd();
                return;
            }
            if (reason == MpvEngine.END_REASON_ERROR)
            {
                MediaItem it = CurrentItem;
                if (it == null) return;
                string msg = "解码失败" + (error != 0 ? "（错误码 " + error + "）" : "");
                if (!string.IsNullOrEmpty(_mpvLastLog)) msg += "：" + _mpvLastLog;
                if (_isLoadingMedia)
                {
                    _isLoadingMedia = false;
                    HandleLoadFailure(it, msg);
                }
                else if (_mediaReady)
                {
                    HandleLoadFailure(it, msg);
                }
            }
        }

        // ---------- 画面比例：自动适配窗口 & 缩放锁定 ----------

        private void FitWindowToContent(int pxW, int pxH)
        {
            if (_suppressAutoFit || pxW <= 0 || pxH <= 0) return;
            if (_isFullscreen || _isMaximized) return;
            if (_hwnd == IntPtr.Zero) return;
            double aspect = pxW / (double)pxH;
            if (aspect < 0.05 || aspect > 20.0) return;
            double sx = DpiX(), sy = DpiY();
            if (sx <= 0.1) sx = 1.0;
            if (sy <= 0.1) sy = 1.0;
            RECT wa;
            double workL, workT, workW, workH;
            if (Native.TryGetMonitorRect(_hwnd, true, out wa) && wa.Width > 0 && wa.Height > 0)
            {
                workL = wa.Left / sx; workT = wa.Top / sy;
                workW = wa.Width / sx; workH = wa.Height / sy;
            }
            else
            {
                Rect r = SystemParameters.WorkArea;
                workL = r.Left; workT = r.Top; workW = r.Width; workH = r.Height;
            }
            // 首选尺寸：素材原始像素（折算为 DIP），过大则等比缩小到工作区 96% × 92% 以内
            double w = pxW / sx, h = pxH / sy;
            double maxW = workW * 0.96, maxH = workH * 0.92;
            double k = 1.0;
            if (w > maxW) k = Math.Min(k, maxW / w);
            if (h > maxH) k = Math.Min(k, maxH / h);
            w *= k; h *= k;
            // 过小的素材：等比放大到至少 420×260（仍不超过工作区上限）
            double minW = 420, minH = 260;
            if (w < minW || h < minH)
            {
                double up = Math.Max(minW / w, minH / h);
                double upMax = Math.Min(maxW / w, maxH / h);
                if (up > upMax) up = upMax;
                if (up > 1.0) { w *= up; h *= up; }
            }
            // 保持窗口中心不变，并限制在工作区内
            double cx = Left + Width / 2.0, cy = Top + Height / 2.0;
            double nl = cx - w / 2.0, nt = cy - h / 2.0;
            if (nl < workL) nl = workL;
            if (nt < workT) nt = workT;
            if (nl + w > workL + workW) nl = workL + workW - w;
            if (nt + h > workT + workH) nt = workT + workH - h;
            if (nl < workL) nl = workL;
            if (nt < workT) nt = workT;
            double oldW = Width, oldH = Height, oldL = Left, oldT = Top;
            _suppressAutoFit = true;
            try
            {
                Left = nl; Top = nt; Width = w; Height = h;
                _normalLeft = nl; _normalTop = nt; _normalWidth = w; _normalHeight = h;
            }
            finally { _suppressAutoFit = false; }
            Diag.Log("AUTOFIT content={0}x{1} aspect={2:0.000} from=({3:0.0},{4:0.0},{5:0.0}x{6:0.0}) to=({7:0.0},{8:0.0},{9:0.0}x{10:0.0})", pxW, pxH, aspect, oldL, oldT, oldW, oldH, nl, nt, w, h);
        }

        private double GetPlayerPositionSeconds()
        {
            if (_mpv == null || !_mpvReady) return -1;
            try
            {
                double s = _mpv.GetTimePos();
                return (double.IsNaN(s) || s < 0) ? -1 : s;
            }
            catch { return -1; }
        }

        private void SetPlayerPositionSeconds(double seconds)
        {
            try
            {
                if (seconds < 0) seconds = 0;
                if (_mpv != null && _mpvReady) _mpv.SeekAbsolute(seconds);
                _lastKnownPos = seconds;
            }
            catch { }
        }

        private void MediaPlaySafe()
        {
            try { if (_mpv != null && _mpvReady) _mpv.SetPause(false); } catch { }
        }

        private void MediaPauseSafe()
        {
            try { if (_mpv != null && _mpvReady) _mpv.SetPause(true); } catch { }
        }

        private void HandleLoadFailure(MediaItem it, string msg)
        {
            _consecutiveFailures++;
            _isLoadingMedia = false;
            _suppressMediaEvents = true;
            StopEngine();
            _suppressMediaEvents = false;
            _mediaReady = false;
            _isPlaying = false;
            _isImage = false;
            _audioModeActive = false;
            _lockAspect = 0;
            _contentAspect = 0;
            _contentPxW = 0;
            _contentPxH = 0;
            ResetAudioTracks();
            UpdateVideoZoom();
            _audioStage.Visibility = Visibility.Collapsed;
            _imageView.BeginAnimation(OpacityProperty, null);
            _imageView.Visibility = Visibility.Collapsed;
            RefreshStageMode();
            _playBtn.SetGlyph(Glyph.Play);
            _seekBar.Enabled = false;
            _totalTime.Text = "--:--";
            _playlistView.InvalidatePlayState();
            if (_infoPanelOpen) RefreshInfoPanel();
            Diag.Log("FAIL idx={0} name=\"{1}\" failures={2}/{3} msg=\"{4}\"", _currentIndex, it.FileName, _consecutiveFailures, _items.Count, (msg ?? "").Replace("\r", " ").Replace("\n", " "));

            if (_items.Count > 1 && _consecutiveFailures < _items.Count)
            {
                ShowHud("无法播放「" + FormatUtil.Trimmed(it.FileName, 16) + "」，已跳到下一项", 1500, true);
                int token = _loadToken;
                _failTimer.Stop();
                _failTimer.Interval = TimeSpan.FromMilliseconds(700);
                _failTimer.Tag = token;
                _failTimer.Start();
            }
            else
            {
                ShowErrorPanel(it, msg);
                ShowChrome(false);
            }
        }

        private void OnFailTimerTick(object sender, EventArgs e)
        {
            _failTimer.Stop();
            int token = _failTimer.Tag is int ? (int)_failTimer.Tag : -1;
            if (token != _loadToken || _items.Count <= 1) return;
            int next = PlaybackNavigator.NextIndex(_items.Count, _currentIndex, _mode, true, _rng, _shuffleHistory);
            Diag.Log("FAIL_SKIP from={0} to={1}", _currentIndex, next);
            LoadIndex(next, true);
        }

        private void ShowErrorPanel(MediaItem it, string msg)
        {
            _errorShown = true;
            _errorFileText.Text = it.FileName;
            string clean = (msg ?? "").Replace("\r", " ").Replace("\n", " ");
            _errorDetailText.Text = "播放引擎无法解码该文件：格式或编码不受支持，或文件已损坏。\n" + FormatUtil.Trimmed(clean, 90);
            _errorPanel.Visibility = Visibility.Visible;
            _dropStage.Visibility = Visibility.Collapsed;
            _imageView.Visibility = Visibility.Collapsed;
            _audioStage.Visibility = Visibility.Collapsed;
            RefreshStageMode();
            _lockAspect = 0;
            _contentAspect = 0;
            _totalTime.Text = "--:--";
            _curTime.Text = "00:00";
            _seekBar.SetRatio(0);
            _seekBar.Enabled = false;
            _playBtn.SetGlyph(Glyph.Play);
            _playlistView.InvalidatePlayState();
        }

        // ---------- 图片 ----------

        private BitmapSource LoadImageSource(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                BitmapFrame frame = null;
                foreach (BitmapFrame f in dec.Frames)
                {
                    if (frame == null || (long)f.PixelWidth * f.PixelHeight > (long)frame.PixelWidth * frame.PixelHeight) frame = f;
                }
                if (frame == null) throw new InvalidOperationException("无法解码图片");
                int orientation = 1;
                try
                {
                    BitmapMetadata meta = frame.Metadata as BitmapMetadata;
                    if (meta != null)
                    {
                        object o = meta.GetQuery("/app1/ifd/{ushort=274}");
                        if (o != null) orientation = Convert.ToInt32(o);
                    }
                }
                catch { orientation = 1; }
                double maxDim = Math.Max(frame.PixelWidth, frame.PixelHeight);
                double scale = maxDim > 4096 ? 4096.0 / maxDim : 1.0;
                TransformGroup tg = new TransformGroup();
                switch (orientation)
                {
                    case 2: tg.Children.Add(new ScaleTransform(-1, 1)); break;
                    case 3: tg.Children.Add(new RotateTransform(180)); break;
                    case 4: tg.Children.Add(new ScaleTransform(1, -1)); break;
                    case 5: tg.Children.Add(new ScaleTransform(-1, 1)); tg.Children.Add(new RotateTransform(90)); break;
                    case 6: tg.Children.Add(new RotateTransform(90)); break;
                    case 7: tg.Children.Add(new ScaleTransform(-1, 1)); tg.Children.Add(new RotateTransform(270)); break;
                    case 8: tg.Children.Add(new RotateTransform(270)); break;
                }
                if (scale < 1.0) tg.Children.Add(new ScaleTransform(scale, scale));
                if (tg.Children.Count == 0)
                {
                    if (frame.IsFrozen) return frame;
                    frame.Freeze();
                    return frame;
                }
                TransformedBitmap tb = new TransformedBitmap(frame, tg);
                tb.Freeze();
                return tb;
            }
        }

        private void LoadImageItem(MediaItem it, int token, bool autoplay)
        {
            try
            {
                BitmapSource src = LoadImageSource(it.Path);
                if (token != _loadToken) return;
                int iw = src.PixelWidth, ih = src.PixelHeight;
                _imageView.BeginAnimation(OpacityProperty, null);
                _imageView.Source = src;
                _imageView.Visibility = Visibility.Visible;
                _imageView.Opacity = 1;
                DoubleAnimation fade = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(240));
                fade.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                fade.FillBehavior = FillBehavior.Stop;
                _imageView.BeginAnimation(OpacityProperty, fade);
                _mediaReady = true;
                _isImage = true;
                _isLoadingMedia = false;
                _isPlaying = autoplay;
                _wasPlayingIntent = autoplay;
                _consecutiveFailures = 0;
                _errorShown = false;
                _errorPanel.Visibility = Visibility.Collapsed;
                _audioStage.Visibility = Visibility.Collapsed;
                RefreshStageMode();
                _contentAspect = iw / (double)ih;
                _contentPxW = iw;
                _contentPxH = ih;
                _lockAspect = _contentAspect;
                FitWindowToContent(iw, ih);
                _imageElapsed = 0;
                _imageDuration = Math.Max(1, _slideshowSeconds);
                _mediaDuration = _imageDuration;
                _lastKnownPos = 0;
                it.Duration = 0;
                _seekBar.Enabled = true;
                _seekBar.SetRatio(0);
                _curTime.Text = "00:00";
                _totalTime.Text = FormatUtil.Time(_imageDuration);
                _playBtn.SetGlyph(_isPlaying ? Glyph.Pause : Glyph.Play);
                _playlistView.InvalidateVisual();
                UpdateAudioInfo(true);
                UpdateProgressUi(true);
                if (_infoPanelOpen) RefreshInfoPanel();
                NoteActivity();
                Diag.Log("IMAGE_READY idx={0} w={1} h={2} interval={3} playing={4} aspect={5:0.000} win={6:0.0}x{7:0.0}", _currentIndex, iw, ih, _slideshowSeconds, _isPlaying ? 1 : 0, _contentAspect, Width, Height);
            }
            catch (Exception ex)
            {
                if (token == _loadToken) HandleLoadFailure(it, ex.Message);
            }
        }

        // ============================ 播放控制 ============================

        private void TogglePlayPause()
        {
            if (_items.Count == 0) { OpenFileDialog(); return; }
            NoteActivity();
            if (_errorShown)
            {
                _consecutiveFailures = 0;
                LoadIndex(_currentIndex, true);
                return;
            }
            if (!_mediaReady && _isLoadingMedia)
            {
                _wasPlayingIntent = !_wasPlayingIntent;
                _isPlaying = _wasPlayingIntent;
                if (!_isPlaying) MediaPauseSafe();
                UpdatePlayButton();
                Diag.Log("ACTION playpause pending -> {0}", _isPlaying ? 1 : 0);
                if (!_isPlaying && !_suppressPauseChrome) ShowChrome(false);
                return;
            }
            if (!_mediaReady) return;
            if (_isImage)
            {
                _isPlaying = !_isPlaying;
                if (_isPlaying) _wasPlayingIntent = true;
                UpdatePlayButton();
                UpdateAudioInfo(true);
                if (!_isPlaying && !_suppressPauseChrome) ShowChrome(false);
                Diag.Log("ACTION playpause -> {0}", _isPlaying ? 1 : 0);
                return;
            }
            if (_isPlaying)
            {
                MediaPauseSafe();
                _isPlaying = false;
                _wasPlayingIntent = false;
                UpdatePlayButton();
                UpdateAudioInfo(true);
                if (!_suppressPauseChrome) ShowChrome(false);
            }
            else
            {
                double posNow = GetPlayerPositionSeconds();
                if (_mediaDuration > 0.05 && posNow >= _mediaDuration - 0.08)
                {
                    SetPlayerPositionSeconds(0);
                }
                MediaPlaySafe();
                _isPlaying = true;
                _wasPlayingIntent = true;
                UpdatePlayButton();
                UpdateAudioInfo(true);
                NoteActivity();
            }
            Diag.Log("ACTION playpause -> {0}", _isPlaying ? 1 : 0);
        }

        private void NextTrack()
        {
            if (_items.Count == 0) return;
            NoteActivity();
            _consecutiveFailures = 0;
            int next = PlaybackNavigator.NextIndex(_items.Count, _currentIndex, _mode, false, _rng, _shuffleHistory);
            Diag.Log("NEXT user=1 from={0} to={1} mode={2}", _currentIndex, next, _mode);
            LoadIndex(next, true);
        }

        private void PrevTrack()
        {
            if (_items.Count == 0) return;
            NoteActivity();
            _consecutiveFailures = 0;
            int prev = PlaybackNavigator.PrevIndex(_items.Count, _currentIndex, _mode, _rng, _shuffleHistory);
            Diag.Log("PREV user=1 from={0} to={1} mode={2}", _currentIndex, prev, _mode);
            LoadIndex(prev, true);
        }

        private void HandleNaturalEnd()
        {
            if (_items.Count == 0) return;
            if (_mode == PlayMode.RepeatOne)
            {
                Diag.Log("REPEAT idx={0}", _currentIndex);
                if (_isImage)
                {
                    _imageElapsed = 0;
                    _imageDuration = Math.Max(1, _slideshowSeconds);
                    UpdateProgressUi(true);
                }
                else
                {
                    // mpv 播完后文件已卸载，直接重新加载当前项实现单曲循环
                    Diag.Log("REPEAT_RELOAD idx={0}", _currentIndex);
                    LoadIndex(_currentIndex, true);
                    return;
                }
                NoteActivity();
                return;
            }
            int next = PlaybackNavigator.NextIndex(_items.Count, _currentIndex, _mode, true, _rng, _shuffleHistory);
            Diag.Log("AUTO_NEXT from={0} to={1} mode={2}", _currentIndex, next, _mode);
            LoadIndex(next, true);
        }

        private void SeekRelative(double delta)
        {
            MediaItem it = CurrentItem;
            if (it == null) return;
            NoteActivity();
            if (_isImage)
            {
                double dur = Math.Max(1, _imageDuration);
                double target = Math.Max(0, Math.Min(dur, _imageElapsed + delta));
                _imageElapsed = target;
                UpdateProgressUi(true);
                ShowHud((delta < 0 ? "快退 15 秒" : "快进 15 秒") + " · " + FormatUtil.Time(target) + " / " + FormatUtil.Time(dur), 900, false);
                Diag.Log("SEEK_REL kind=image delta={0:0} pos={1:0.00} dur={2:0.00}", delta, target, dur);
                if (_isPlaying && _imageElapsed >= dur)
                {
                    if (_mode == PlayMode.RepeatOne) { _imageElapsed = 0; UpdateProgressUi(true); }
                    else HandleNaturalEnd();
                }
                return;
            }
            if (!_mediaReady || _mediaDuration <= 0.05)
            {
                ShowHud("文件尚未就绪，请稍候", 800, false);
                return;
            }
            double cur = GetPlayerPositionSeconds();
            if (cur < 0) cur = _lastKnownPos;
            double t = Math.Max(0, Math.Min(_mediaDuration, cur + delta));
            SetPlayerPositionSeconds(t);
            UpdateProgressUi(true);
            ShowHud((delta < 0 ? "快退 15 秒" : "快进 15 秒") + " · " + FormatUtil.Time(t) + " / " + FormatUtil.Time(_mediaDuration), 900, false);
            Diag.Log("SEEK_REL delta={0:0} pos={1:0.00} dur={2:0.00}", delta, t, _mediaDuration);
        }

        private void OnSeekChanged(double ratio)
        {
            _pendingSeekRatio = Math.Max(0, Math.Min(1, ratio));
            _seeking = true;
            NoteActivity();
            UpdateProgressUi(true);
        }

        private void OnSeekCompleted(double ratio)
        {
            _pendingSeekRatio = Math.Max(0, Math.Min(1, ratio));
            _seeking = false;
            NoteActivity();
            MediaItem it = CurrentItem;
            if (it == null) return;
            if (_isImage)
            {
                _imageElapsed = _pendingSeekRatio * Math.Max(1, _imageDuration);
                UpdateProgressUi(true);
                Diag.Log("SEEK_ABS kind=image pos={0:0.00} dur={1:0.00}", _imageElapsed, _imageDuration);
                return;
            }
            if (_mediaReady && _mediaDuration > 0.05)
            {
                double target = _pendingSeekRatio * _mediaDuration;
                SetPlayerPositionSeconds(target);
                UpdateProgressUi(true);
                Diag.Log("SEEK_ABS pos={0:0.00} dur={1:0.00}", target, _mediaDuration);
            }
        }

        // ---------- 音量 ----------

        private void ApplyVolumeToMedia()
        {
            try
            {
                if (_mpv != null && _mpvReady)
                {
                    _mpv.SetVolume(_muted ? 0 : _volume);
                    _mpv.SetMute(_muted);
                }
            }
            catch { }
        }

        private void SetVolumeInternal(int newVol, bool user, bool silent)
        {
            newVol = Math.Max(0, Math.Min(100, newVol));
            _volume = newVol;
            if (_volume > 0) _volumeBeforeMute = _volume;
            if (user && newVol > 0) _muted = false;
            ApplyVolumeToMedia();
            _volumeBar.SetRatio(_muted ? 0 : _volume / 100.0);
            _volumePct.Text = _muted ? "静音" : (_volume + "%");
            bool silentNow = _muted || _volume == 0;
            _volumeBtn.SetGlyph(silentNow ? Glyph.VolumeMute : (_volume < 50 ? Glyph.VolumeLow : Glyph.VolumeHigh));
            if (user && !silent)
            {
                ShowHud(silentNow ? "已静音" : "音量 " + _volume + "%", 800, false);
                Diag.Log("VOLUME vol={0} muted={1}", _volume, _muted ? 1 : 0);
            }
        }

        private void AdjustVolume(int delta)
        {
            NoteActivity();
            SetVolumeInternal(_volume + delta, true, false);
        }

        private void ToggleMute()
        {
            NoteActivity();
            bool silentNow = _muted || _volume == 0;
            if (silentNow)
            {
                if (_volume == 0) _volume = _volumeBeforeMute > 0 ? _volumeBeforeMute : 50;
                _muted = false;
            }
            else
            {
                _volumeBeforeMute = _volume;
                _muted = true;
            }
            ApplyVolumeToMedia();
            _volumeBar.SetRatio(_muted ? 0 : _volume / 100.0);
            _volumePct.Text = _muted ? "静音" : (_volume + "%");
            bool silent = _muted || _volume == 0;
            _volumeBtn.SetGlyph(silent ? Glyph.VolumeMute : (_volume < 50 ? Glyph.VolumeLow : Glyph.VolumeHigh));
            ShowHud(silent ? "已静音" : "音量 " + _volume + "%", 800, false);
            Diag.Log("VOLUME vol={0} muted={1}", _volume, _muted ? 1 : 0);
        }

        private void OnVolumeSliderChanged(double ratio)
        {
            NoteActivity();
            int v = (int)Math.Round(Math.Max(0, Math.Min(1, ratio)) * 100);
            if (v > 0) _muted = false;
            SetVolumeInternal(v, true, false);
        }

        // ---------- 图片轮播间隔 ----------

        private static readonly int[] SlidePresets = { 1, 2, 3, 4, 5, 6, 8, 10, 12, 15, 20, 30 };

        private void UpdateIntervalLabel()
        {
            _intervalLabel.Text = "图片 " + _slideshowSeconds + " 秒";
        }

        private void StepSlideshow(int dir)
        {
            NoteActivity();
            int idx = 0;
            int best = int.MaxValue;
            for (int i = 0; i < SlidePresets.Length; i++)
            {
                int d = Math.Abs(SlidePresets[i] - _slideshowSeconds);
                if (d < best) { best = d; idx = i; }
            }
            int ni = Math.Max(0, Math.Min(SlidePresets.Length - 1, idx + dir));
            int ns = SlidePresets[ni];
            if (ns == _slideshowSeconds)
            {
                if (dir < 0 && idx > 0) ns = SlidePresets[idx - 1];
                else if (dir > 0 && idx < SlidePresets.Length - 1) ns = SlidePresets[idx + 1];
            }
            _slideshowSeconds = ns;
            UpdateIntervalLabel();
            if (_infoPanelOpen) RefreshInfoPanel();
            if (_isImage)
            {
                _imageDuration = Math.Max(1, _slideshowSeconds);
                _mediaDuration = _imageDuration;
                if (_imageElapsed > _imageDuration) _imageElapsed = _imageDuration;
                UpdateProgressUi(true);
            }
            _playlistView.InvalidateVisual();
            ShowHud("图片轮播间隔：" + _slideshowSeconds + " 秒", 900, false);
            Diag.Log("INTERVAL seconds={0}", _slideshowSeconds);
        }

        // ---------- 播放顺序 ----------

        private string ModeLabel(PlayMode m)
        {
            switch (m)
            {
                case PlayMode.Reverse: return "倒序播放";
                case PlayMode.RepeatOne: return "单曲循环";
                case PlayMode.Shuffle: return "随机顺序";
                default: return "顺序播放";
            }
        }

        private void OnModeButtonClick(object sender, EventArgs e)
        {
            ModeButton b = sender as ModeButton;
            if (b == null) return;
            SetPlayMode(b.Mode, true);
        }

        private void SetPlayMode(PlayMode m, bool user)
        {
            _mode = m;
            _shuffleHistory.Clear();
            ApplyModeButtons();
            if (user)
            {
                NoteActivity();
                ShowHud("播放顺序：" + ModeLabel(m), 900, false);
            }
            Diag.Log("MODE mode={0}", m);
        }

        // ---------- 播放列表 ----------

        private void SetPlaylist(bool open)
        {
            if (_items.Count == 0) open = false;
            _playlistRequested = open;
            _settings.PlaylistOpen = open; // 记住播放列表状态：下次打开文件 / 下次启动时沿用
            if (open && !_chromeVisible) ShowChrome(false);
            NoteActivity();
            UpdatePlaylistVisibility();
            if (open && _currentIndex >= 0) _playlistView.EnsureVisible(_currentIndex);
            Diag.Log("PLAYLIST open={0} count={1}", open ? 1 : 0, _items.Count);
        }

        private void OnPlaylistItemActivated(int idx)
        {
            if (idx < 0 || idx >= _items.Count) return;
            NoteActivity();
            if (idx == _currentIndex)
            {
                if (_errorShown) { _consecutiveFailures = 0; LoadIndex(idx, true); }
                else if (!_isPlaying) { SetPlayingAfterPick(); }
                return;
            }
            _consecutiveFailures = 0;
            _shuffleHistory.Clear();
            Diag.Log("PLAYLIST_PICK idx={0}", idx);
            LoadIndex(idx, true);
        }

        private void SetPlayingAfterPick()
        {
            if (!_mediaReady && !_isImage) return;
            if (_isImage)
            {
                _isPlaying = true;
                _wasPlayingIntent = true;
                UpdatePlayButton();
                UpdateAudioInfo(true);
                NoteActivity();
                return;
            }
            MediaPlaySafe();
            _isPlaying = true;
            _wasPlayingIntent = true;
            UpdatePlayButton();
            UpdateAudioInfo(true);
            NoteActivity();
        }

        private void OnPlaylistRemoveRequested(int idx)
        {
            if (idx < 0 || idx >= _items.Count) return;
            bool wasCurrent = idx == _currentIndex;
            _items.RemoveAt(idx);
            _playlistCountText.Text = _items.Count + " 项";
            if (_items.Count == 0)
            {
                ClearPlaylistInternal(true);
                Diag.Log("REMOVE idx={0} remaining=0", idx);
                return;
            }
            if (wasCurrent)
            {
                StartLoadTransition();
                _currentIndex = -1;
                int next = Math.Min(idx, _items.Count - 1);
                _playlistView.NotifyItemsChanged();
                _playlistView.EnsureVisible(next);
                Diag.Log("REMOVE idx={0} wasCurrent=1 remaining={1}", idx, _items.Count);
                LoadIndex(next, true);
            }
            else
            {
                if (idx < _currentIndex) _currentIndex--;
                _playlistView.NotifyItemsChanged();
                _playlistCountText.Text = _items.Count + " 项";
                UpdateTitleUi(CurrentItem, _currentIndex);
                Diag.Log("REMOVE idx={0} wasCurrent=0 remaining={1}", idx, _items.Count);
            }
            UpdatePlaylistVisibility();
            NoteActivity();
        }

        private void OnPlaylistRevealRequested(int idx)
        {
            if (idx < 0 || idx >= _items.Count) return;
            try
            {
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + _items[idx].Path + "\"");
            }
            catch { }
        }

        private void ClearPlaylist()
        {
            if (_items.Count == 0) return;
            ClearPlaylistInternal(false);
            Diag.Log("CLEAR");
        }

        private void ClearPlaylistInternal(bool fromRemove)
        {
            _failTimer.Stop();
            _loadToken++;
            _suppressMediaEvents = true;
            StopEngine();
            _suppressMediaEvents = false;
            ResetAudioTracks();
            UpdateVideoZoom();
            _items.Clear();
            _shuffleHistory.Clear();
            _currentIndex = -1;
            _consecutiveFailures = 0;
            UpdatePresenceUi();
            if (!fromRemove)
            {
                NoteActivity();
                ShowHud("播放列表已清空", 1100, false);
            }
            ShowChrome(false);
        }

        // ---------- 全屏 / 最大化 / 最小化 ----------

        private double DpiX()
        {
            try { return VisualTreeHelper.GetDpi(this).DpiScaleX; } catch { return 1.0; }
        }

        private double DpiY()
        {
            try { return VisualTreeHelper.GetDpi(this).DpiScaleY; } catch { return 1.0; }
        }

        private void SetWindowBoundsDip(double left, double top, double width, double height)
        {
            Left = left; Top = top;
            Width = Math.Max(MinWidth, width);
            Height = Math.Max(MinHeight, height);
        }

        private void MinimizeWindow()
        {
            Diag.Log("ACTION minimize");
            try
            {
                // 最小化前先记下当前窗口位置：系统缩放（系统移动/缩放循环）后 WPF 的 Left/Top 可能过期，恢复时会跳位
                RECT wr;
                if (!_isFullscreen && _hwnd != IntPtr.Zero && Native.TryGetWindowRect(_hwnd, out wr) &&
                    wr.Width > 8 && wr.Height > 8 && wr.Left > -30000)
                {
                    double sx = DpiX(), sy = DpiY();
                    _wasMinimized = true;
                    _preMinLeft = wr.Left / sx; _preMinTop = wr.Top / sy;
                    _preMinWidth = wr.Width / sx; _preMinHeight = wr.Height / sy;
                }
            }
            catch { }
            WindowState = WindowState.Minimized;
        }

        private void ToggleFullscreen()
        {
            if (!_isFullscreen) EnterFullscreen();
            else ExitFullscreen();
        }

        private void EnterFullscreen()
        {
            if (_isFullscreen) return;
            // 保存进入全屏前的状态
            if (_isMaximized)
            {
                _wasMaximizedBeforeFullscreen = true;
                _restoreLeft = _normalLeft; _restoreTop = _normalTop; _restoreWidth = _normalWidth; _restoreHeight = _normalHeight;
                _isMaximized = false;
            }
            else
            {
                _wasMaximizedBeforeFullscreen = false;
                _restoreLeft = Left; _restoreTop = Top; _restoreWidth = Width; _restoreHeight = Height;
            }
            _isFullscreen = true;
            WindowState = WindowState.Normal;
            Topmost = true;
            _wc.ResizeBorderThickness = new Thickness(0);
            RECT mon;
            double sx = DpiX(), sy = DpiY();
            if (Native.TryGetMonitorRect(_hwnd, false, out mon) && mon.Width > 0 && mon.Height > 0)
            {
                Left = mon.Left / sx;
                Top = mon.Top / sy;
                Width = mon.Width / sx;
                Height = mon.Height / sy;
            }
            else
            {
                Left = SystemParameters.VirtualScreenLeft;
                Top = SystemParameters.VirtualScreenTop;
                Width = SystemParameters.PrimaryScreenWidth;
                Height = SystemParameters.PrimaryScreenHeight;
            }
            ApplyDwmLook();
            UpdatePlaylistVisibility();
            NoteActivity();
            ShowChrome(true);
            Diag.Log("FULLSCREEN on=1 left={0:0.0} top={1:0.0} w={2:0.0} h={3:0.0}", Left, Top, Width, Height);
        }

        private void ExitFullscreen()
        {
            if (!_isFullscreen) return;
            _isFullscreen = false;
            Topmost = false;
            _wc.ResizeBorderThickness = new Thickness(6);
            WindowState = WindowState.Normal;
            if (_wasMaximizedBeforeFullscreen)
            {
                bool was = _wasMaximizedBeforeFullscreen;
                _wasMaximizedBeforeFullscreen = false;
                SetWindowBoundsDip(_restoreLeft, _restoreTop, _restoreWidth, _restoreHeight);
                ApplyMaximizedBounds();
                _isMaximized = true;
                if (was) Diag.Log("MAXIMIZED on=1 fromFullscreen=1");
            }
            else
            {
                SetWindowBoundsDip(_restoreLeft, _restoreTop, _restoreWidth, _restoreHeight);
                _isMaximized = false;
            }
            ApplyDwmLook();
            UpdatePlaylistVisibility();
            NoteActivity();
            ShowChrome(true);
            Diag.Log("FULLSCREEN on=0");
        }

        private void ApplyMaximizedBounds()
        {
            RECT wa;
            double sx = DpiX(), sy = DpiY();
            if (Native.TryGetMonitorRect(_hwnd, true, out wa) && wa.Width > 0 && wa.Height > 0)
            {
                Left = wa.Left / sx;
                Top = wa.Top / sy;
                Width = wa.Width / sx;
                Height = wa.Height / sy;
            }
            else
            {
                Rect r = SystemParameters.WorkArea;
                Left = r.Left; Top = r.Top; Width = r.Width; Height = r.Height;
            }
        }

        private void ToggleMaximize()
        {
            NoteActivity();
            if (_isFullscreen)
            {
                ExitFullscreen();
                return;
            }
            if (WindowState == WindowState.Minimized) return;
            if (_isMaximized)
            {
                _isMaximized = false;
                SetWindowBoundsDip(_normalLeft, _normalTop, _normalWidth, _normalHeight);
                ApplyDwmLook();
                UpdatePlaylistVisibility();
                Diag.Log("MAXIMIZED on=0");
            }
            else
            {
                _normalLeft = Left; _normalTop = Top; _normalWidth = Width; _normalHeight = Height;
                _isMaximized = true;
                ApplyMaximizedBounds();
                ApplyDwmLook();
                UpdatePlaylistVisibility();
                Diag.Log("MAXIMIZED on=1");
            }
        }

        // ============================ 标题栏拖动 ============================

        private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                e.Handled = true;
                return;
            }
            if (e.ButtonState != MouseButtonState.Pressed) return;
            if (_isFullscreen) return;
            StartWindowDrag();
            e.Handled = true;
        }

        // 在画面区或窗口空白处按下左键即可拖动窗口（交给系统移动循环，叠加层随窗口同步移动）
        private void StartWindowDrag()
        {
            if (_isFullscreen) return;
            if (WindowState == WindowState.Minimized) return;
            POINT cp;
            Native.TryGetCursorPos(out cp);
            RECT r0;
            Native.TryGetWindowRect(_hwnd, out r0);
            _windowDragging = true;
            NoteActivity();
            Diag.Log("DRAG start");
            Native.BeginSystemMove(_hwnd);
            _windowDragging = false;
            RECT r1;
            Native.TryGetWindowRect(_hwnd, out r1);
            bool moved = r1.Left != r0.Left || r1.Top != r0.Top;
            if (moved && _isMaximized && !_isFullscreen)
            {
                // 从最大化状态直接拖动：恢复为普通尺寸并跟随光标位置
                POINT cp2;
                Native.TryGetCursorPos(out cp2);
                double sx = DpiX(), sy = DpiY();
                if (sx <= 0.1) sx = 1.0;
                if (sy <= 0.1) sy = 1.0;
                RECT wa;
                double ratio = 0.5;
                if (Native.TryGetMonitorRect(_hwnd, true, out wa) && wa.Width > 0)
                {
                    ratio = (cp.X - wa.Left) / (double)wa.Width;
                    ratio = Math.Max(0.06, Math.Min(0.94, ratio));
                }
                _isMaximized = false;
                Width = _normalWidth;
                Height = _normalHeight;
                Left = cp2.X / sx - Width * ratio;
                Top = cp2.Y / sy - 16;
                ApplyDwmLook();
                UpdatePlaylistVisibility();
            }
            try { SyncOverlayBounds(); } catch { }
            NoteActivity();
            Diag.Log("DRAG end moved={0}", moved ? 1 : 0);
        }

        private void EndWindowDrag()
        {
            _windowDragging = false;
        }

        private static bool IsInteractiveType(DependencyObject d)
        {
            return d is IconButton || d is PillButton || d is ModeButton || d is SeekBar || d is VolumeBar || d is PlaylistView || d is ButtonBase || d is System.Windows.Controls.Primitives.Thumb;
        }

        // 是否允许从该元素开始拖动窗口（排除按钮、滑块、列表、标题栏、错误卡片；空状态除“选择文件”按钮外均可拖动）
        private bool CanStartWindowDragFrom(DependencyObject src, Point stagePt)
        {
            DependencyObject d = src;
            while (d != null)
            {
                if (IsInteractiveType(d)) return false;
                if (ReferenceEquals(d, _playlistPanel) || ReferenceEquals(d, _errorPanel) || ReferenceEquals(d, _topBar) ||
                    ReferenceEquals(d, _dropOverlay) || ReferenceEquals(d, _subPanel) || ReferenceEquals(d, _audioPanel) ||
                    ReferenceEquals(d, _infoPanel)) return false;
                if (ReferenceEquals(d, _dropStage)) return _dropStage == null || !_dropStage.IsPointOnButton(stagePt);
                if (ReferenceEquals(d, _stage) || ReferenceEquals(d, _bottomBar) || ReferenceEquals(d, _root)) return true;
                d = VisualTreeHelper.GetParent(d);
            }
            return false;
        }

        // 是否是“画面区”（舞台上的视频/图片/音频背景，或视频模式下裸露出的根背景，不含错误卡片、空状态、顶栏、控件）
        private bool IsStageSurface(DependencyObject src)
        {
            DependencyObject d = src;
            while (d != null)
            {
                if (IsInteractiveType(d)) return false;
                if (ReferenceEquals(d, _errorPanel) || ReferenceEquals(d, _dropStage) || ReferenceEquals(d, _dropOverlay) ||
                    ReferenceEquals(d, _topBar) || ReferenceEquals(d, _playlistPanel) || ReferenceEquals(d, _bottomBar) ||
                    ReferenceEquals(d, _subPanel) || ReferenceEquals(d, _audioPanel) || ReferenceEquals(d, _infoPanel)) return false;
                if (ReferenceEquals(d, _stage) || ReferenceEquals(d, _root) || ReferenceEquals(d, _chrome)) return true;
                d = VisualTreeHelper.GetParent(d);
            }
            return false;
        }

        private void OnPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_windowDragging) return;
            POINT cp;
            if (Native.TryGetCursorPos(out cp))
            {
                if (!_chromeVisible)
                {
                    // 忽略布局变化导致的“原地”鼠标事件；光标真正移动才唤出控件
                    if (cp.X == _hideCursorX && cp.Y == _hideCursorY) return;
                    if (_items.Count > 0) ShowChrome(false);
                }
            }
            else if (!_chromeVisible && _items.Count > 0)
            {
                ShowChrome(false);
            }
            NoteActivity();
            // 窗口边缘的缩放光标（叠加层盖住了主窗口的边框，需要自己给出边缘反馈）
            try
            {
                DependencyObject srcM = e.OriginalSource as DependencyObject;
                int ht = (_windowDragging || IsInInteractiveTree(srcM)) ? 0 : ResizeHitTest(e.GetPosition(_root));
                Cursor want = ResizeCursor(ht);
                if (!ReferenceEquals(_root.Cursor, want)) _root.Cursor = want;
            }
            catch { }
        }

        // 窗口边缘命中测试（与 WindowChrome.ResizeBorderThickness = 6 对应）
        private int ResizeHitTest(Point p)
        {
            if (_isFullscreen || _isMaximized) return 0;
            double w = _root.ActualWidth, h = _root.ActualHeight;
            if (w < 24 || h < 24) return 0;
            // 边：6 DIP；角：10 DIP（系统圆角半径 8 DIP，可见角像素落在 6~8 DIP 之间，放宽角的判定区，否则拖角会变成移动窗口）
            const double t = 6.0;
            const double c = 10.0;
            bool left = p.X <= t, right = p.X >= w - t, top = p.Y <= t, bottom = p.Y >= h - t;
            bool cLeft = p.X <= c, cRight = p.X >= w - c, cTop = p.Y <= c, cBottom = p.Y >= h - c;
            if ((left && top) || (cLeft && cTop)) return 13;      // HTTOPLEFT
            if ((right && top) || (cRight && cTop)) return 14;    // HTTOPRIGHT
            if ((left && bottom) || (cLeft && cBottom)) return 16; // HTBOTTOMLEFT
            if ((right && bottom) || (cRight && cBottom)) return 17; // HTBOTTOMRIGHT
            if (left) return 10;             // HTLEFT
            if (right) return 11;            // HTRIGHT
            if (top) return 12;              // HTTOP
            if (bottom) return 15;           // HTBOTTOM
            return 0;
        }

        private static Cursor ResizeCursor(int ht)
        {
            switch (ht)
            {
                case 10: case 11: return Cursors.SizeWE;
                case 12: case 15: return Cursors.SizeNS;
                case 13: case 17: return Cursors.SizeNWSE;
                case 14: case 16: return Cursors.SizeNESW;
                default: return null;
            }
        }

        private static bool IsInInteractiveTree(DependencyObject d)
        {
            while (d != null)
            {
                if (IsInteractiveType(d)) return true;
                d = VisualTreeHelper.GetParent(d);
            }
            return false;
        }

        private static string SrcChain(DependencyObject d)
        {
            string s = "";
            int guard = 0;
            while (d != null && guard++ < 14)
            {
                s += (s.Length > 0 ? "<" : "") + d.GetType().Name;
                d = VisualTreeHelper.GetParent(d);
            }
            return s;
        }

        private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            // 叠加层是不激活窗口（WS_EX_NOACTIVATE）：点击时主动激活主窗口，键盘快捷键才能持续生效
            if (!IsActive)
            {
                try { Activate(); } catch { }
            }
            if (e.ChangedButton == MouseButton.Middle)
            {
                Diag.Log("ACTION middle_fullscreen");
                ToggleFullscreen();
                e.Handled = true;
                return;
            }
            if (e.ChangedButton != MouseButton.Left)
            {
                NoteActivity();
                return;
            }
            if (!_chromeVisible && _items.Count > 0) ShowChrome(false);
            NoteActivity();

            DependencyObject src = e.OriginalSource as DependencyObject;
            if (_subPanelOpen && !IsDescendantOf(src, _subPanel) && !IsDescendantOf(src, _subBtn))
            {
                SetSubPanelOpen(false);
            }
            if (_audioPanelOpen && !IsDescendantOf(src, _audioPanel) && !IsDescendantOf(src, _audioBtn))
            {
                SetAudioPanelOpen(false);
            }
            if (_infoPanelOpen && !IsDescendantOf(src, _infoPanel) && !IsDescendantOf(src, _infoBtn))
            {
                SetInfoPanelOpen(false);
            }
            if (e.ClickCount == 2)
            {
                if (_windowDragging) EndWindowDrag();
                if (src != null && _items.Count > 0 && IsStageSurface(src))
                {
                    Diag.Log("ACTION dblclick_playpause");
                    TogglePlayPause();
                    e.Handled = true;
                }
                return;
            }
            if (e.ClickCount != 1) return;
            if (e.ButtonState == MouseButtonState.Pressed && src != null)
            {
                if (!IsInInteractiveTree(src))
                {
                    int ht = ResizeHitTest(e.GetPosition(_root));
                    if (ht != 0)
                    {
                        Diag.Log("RESIZE start ht={0}", ht);
                        Native.BeginSystemResize(_hwnd, ht);
                        try { SyncOverlayBounds(); } catch { }
                        NoteActivity();
                        Diag.Log("RESIZE end");
                        e.Handled = true;
                        return;
                    }
                }
                if (CanStartWindowDragFrom(src, e.GetPosition(_dropStage)))
                {
                    StartWindowDrag();
                    e.Handled = true;
                }
            }
        }

        private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_windowDragging)
            {
                EndWindowDrag();
                NoteActivity();
            }
        }

        private void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_windowDragging)
            {
                _windowDragging = false;
            }
        }

        // ============================ 画面区右键菜单 ============================

        private void OnPreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            DependencyObject src = e.OriginalSource as DependencyObject;
            if (_items.Count == 0 || CurrentItem == null || !IsStageSurface(src)) return;
            if (!IsActive)
            {
                try { Activate(); } catch { }
            }
            NoteActivity();
            if (!_chromeVisible) ShowChrome(false);
            if (_subPanelOpen) SetSubPanelOpen(false);
            if (_audioPanelOpen) SetAudioPanelOpen(false);
            if (_infoPanelOpen) SetInfoPanelOpen(false);
            ShowStageContextMenu();
            e.Handled = true;
        }

        private MenuItem StageMenuItem(string header, bool enabled, Action action)
        {
            return PlaylistView.MakeMenuItem(header, enabled, delegate
            {
                NoteActivity();
                if (!_chromeVisible && _items.Count > 0) ShowChrome(false);
                try { if (action != null) action(); }
                catch (Exception ex) { Diag.Log("CTX_ERR {0}", ex.Message); }
            });
        }

        private void ShowStageContextMenu()
        {
            if (_contextMenu != null)
            {
                try { _contextMenu.IsOpen = false; } catch { }
            }
            MediaItem it = CurrentItem;
            if (it == null) return;
            bool has = _items.Count > 0;
            bool videoItem = it.Kind == MediaKind.Video && !_isImage;

            ContextMenu menu = PlaylistView.CreateMenu();
            menu.PlacementTarget = _root;
            ContextMenu self = menu;
            _contextMenu = menu;
            _contextMenuOpen = true;
            menu.Closed += delegate
            {
                if (ReferenceEquals(_contextMenu, self)) { _contextMenu = null; _contextMenuOpen = false; }
                NoteActivity();
                Diag.Log("CTX_MENU open=0");
            };

            menu.Items.Add(StageMenuItem("打开文件…", true, delegate { OpenFileDialog(); }));
            menu.Items.Add(PlaylistView.MakeMenuSeparator());
            menu.Items.Add(StageMenuItem(_isPlaying ? "暂停" : "播放", true, delegate { TogglePlayPause(); }));
            menu.Items.Add(StageMenuItem("上一首 / 上一张", has, delegate { PrevTrack(); }));
            menu.Items.Add(StageMenuItem("下一首 / 下一张", has, delegate { NextTrack(); }));
            menu.Items.Add(StageMenuItem("后退 15 秒", true, delegate { SeekRelative(-15); }));
            menu.Items.Add(StageMenuItem("前进 15 秒", true, delegate { SeekRelative(15); }));
            menu.Items.Add(PlaylistView.MakeMenuSeparator());
            menu.Items.Add(StageMenuItem(_playlistRequested ? "隐藏播放列表" : "显示播放列表", has, delegate { SetPlaylist(!_playlistRequested); }));
            if (_isImage)
            {
                menu.Items.Add(StageMenuItem("图片间隔 −1 秒（当前 " + _slideshowSeconds + " 秒）", true, delegate { StepSlideshow(-1); }));
                menu.Items.Add(StageMenuItem("图片间隔 +1 秒（当前 " + _slideshowSeconds + " 秒）", true, delegate { StepSlideshow(1); }));
            }
            menu.Items.Add(PlaylistView.MakeMenuSeparator());
            menu.Items.Add(StageMenuItem(_subEnabled ? "关闭字幕" : "开启字幕", true, delegate { ToggleSubtitlesEnabled(); }));
            menu.Items.Add(StageMenuItem("载入字幕 1…", videoItem, delegate { PickSubtitleFile(1); }));
            menu.Items.Add(StageMenuItem("载入字幕 2…", videoItem, delegate { PickSubtitleFile(2); }));
            if (_subA != null) menu.Items.Add(StageMenuItem("清除字幕 1", true, delegate { ClearSubtitleGroup(1); }));
            if (_subB != null) menu.Items.Add(StageMenuItem("清除字幕 2", true, delegate { ClearSubtitleGroup(2); }));
            if (_audioTracks.Count > 1)
            {
                menu.Items.Add(PlaylistView.MakeMenuSeparator());
                bool auto = _audioTrackChoice < 0;
                menu.Items.Add(StageMenuItem((auto ? "● " : "○ ") + "音轨：自动（文件默认配音）", true, delegate { SelectAudioTrack(-1); }));
                for (int i = 0; i < _audioTracks.Count; i++)
                {
                    MpvEngine.AudioTrack t = _audioTracks[i];
                    bool sel = !auto && _audioTrackChoice == t.Id;
                    string label = "音轨 " + (i + 1) + " · " + AudioTrackName(t, i + 1);
                    int id = t.Id;
                    menu.Items.Add(StageMenuItem((sel ? "● " : "○ ") + label, true, delegate { SelectAudioTrack(id); }));
                }
            }
            menu.Items.Add(PlaylistView.MakeMenuSeparator());
            menu.Items.Add(StageMenuItem("文件详情", true, delegate { SetInfoPanelOpen(true); }));
            menu.Items.Add(StageMenuItem(_isFullscreen ? "退出全屏" : "进入全屏", true, delegate { ToggleFullscreen(); }));
            menu.IsOpen = true;
            Diag.Log("CTX_MENU open=1 kind={0} items={1}", it.Kind, menu.Items.Count);
        }

        private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            NoteActivity();
            // 鼠标滚轮调节音量：向上 +5%，向下 -5%（滚轮一格 delta=120；高精度滚轮的小增量会累计到一格再调节）
            _wheelAcc += e.Delta;
            int steps = 0;
            while (_wheelAcc >= 120) { _wheelAcc -= 120; steps++; }
            while (_wheelAcc <= -120) { _wheelAcc += 120; steps--; }
            if (steps != 0) AdjustVolume(steps * 5);
            e.Handled = true;
        }

        // ============================ 键盘 ============================

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_playlistView != null && _playlistView.IsMenuOpen) return;
            if (_contextMenuOpen) return;

            bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;

            // 兼容输入法或 Alt 组合键产生的包装键
            Key key = e.Key;
            if (key == Key.System) key = e.SystemKey;
            if (key == Key.ImeProcessed) key = e.ImeProcessedKey;

            if (alt && key == Key.Enter)
            {
                ToggleFullscreen();
                e.Handled = true;
                return;
            }
            if (ctrl && key == Key.O)
            {
                OpenFileDialog();
                e.Handled = true;
                return;
            }
            if (ctrl && key == Key.L)
            {
                if (_items.Count > 0) { SetPlaylist(!_playlistRequested); e.Handled = true; }
                return;
            }
            if (ctrl && key == Key.N)
            {
                if (_items.Count > 0) { NextTrack(); e.Handled = true; }
                return;
            }
            if (ctrl && key == Key.P)
            {
                if (_items.Count > 0) { PrevTrack(); e.Handled = true; }
                return;
            }
            switch (key)
            {
                case Key.Left:
                    // 图片播放模式下：← = 上一张（与上一首一致，遵循当前播放顺序）
                    if (_isImage && CurrentItem != null) PrevTrack();
                    else SeekRelative(-15);
                    e.Handled = true;
                    break;
                case Key.Right:
                    // 图片播放模式下：→ = 下一张
                    if (_isImage && CurrentItem != null) NextTrack();
                    else SeekRelative(15);
                    e.Handled = true;
                    break;
                case Key.Up:
                    AdjustVolume(5);
                    e.Handled = true;
                    break;
                case Key.Down:
                    AdjustVolume(-5);
                    e.Handled = true;
                    break;
                case Key.Space:
                    // 空格暂停时不主动唤出控件（保持影院式的干净画面）；鼠标在窗口上有活动时才会浮现控件
                    _suppressPauseChrome = true;
                    try { TogglePlayPause(); }
                    finally { _suppressPauseChrome = false; }
                    e.Handled = true;
                    break;
                case Key.Escape:
                    if (_infoPanelOpen) { SetInfoPanelOpen(false); e.Handled = true; }
                    else if (_subPanelOpen) { SetSubPanelOpen(false); e.Handled = true; }
                    else if (_audioPanelOpen) { SetAudioPanelOpen(false); e.Handled = true; }
                    else if (_isFullscreen) { ExitFullscreen(); e.Handled = true; }
                    else if (!_chromeVisible) { ShowChrome(false); e.Handled = true; }
                    break;
                case Key.P:
                    if (_items.Count > 0) { SetPlaylist(!_playlistRequested); e.Handled = true; }
                    break;
            }
        }

        // ============================ 定时刷新 ============================

        private void OnTick(object sender, EventArgs e)
        {
            double nowMs = (double)NowMs();
            double dt = (nowMs - _lastTickMs) / 1000.0;
            _lastTickMs = nowMs;
            if (dt < 0) dt = 0;
            if (dt > 0.25) dt = 0.25;
            _phase += dt;

            if (_mpv != null && _mpvReady && !_suppressMediaEvents)
            {
                try { _mpv.PollEvents(); } catch (Exception ex) { Diag.Log("MPV_POLL_ERR {0}", ex.Message); }
            }

            // 看门狗：叠加层与主窗口位置/尺寸保持一致（最小化恢复、系统缩放等路径上事件先于状态更新，单靠消息钩子不可靠）
            try { SyncOverlayBounds(); } catch { }

            MediaItem it = CurrentItem;
            if (it != null)
            {
                if (_isLoadingMedia && !_mediaReady && NowMs() - _loadStartMs > 9000)
                {
                    _isLoadingMedia = false;
                    Diag.Log("OPEN_TIMEOUT idx={0}", _currentIndex);
                    HandleLoadFailure(it, "打开超时：文件格式不受支持，或文件已损坏");
                }
                if (_isImage)
                {
                    if (_isPlaying && !_seeking && _imageDuration > 0)
                    {
                        _imageElapsed += dt;
                        if (_imageElapsed >= _imageDuration)
                        {
                            if (_mode == PlayMode.RepeatOne)
                            {
                                _imageElapsed = 0;
                            }
                            else
                            {
                                _imageElapsed = _imageDuration;
                                UpdateProgressUi(false);
                                HandleNaturalEnd();
                                return;
                            }
                        }
                    }
                    UpdateProgressUi(false);
                }
                else
                {
                    if (_mediaReady && _mediaDuration > 0.05 && !_seeking)
                    {
                        try
                        {
                            double p = GetPlayerPositionSeconds();
                            if (p >= 0) _lastKnownPos = p;
                        }
                        catch { }
                    }
                    UpdateProgressUi(false);
                }

                if (_isImage)
                {
                    // 图片无需动态组件
                }
                else
                {
                    _audioStage.Tick(dt, _isPlaying && _mediaReady);
                }
                _playlistView.TickAnimation(_phase, _isPlaying && _mediaReady && !_errorShown);

                if (_chromeVisible && _isPlaying && _mediaReady && _items.Count > 0)
                {
                    if (!IsUserBusy() && NowMs() - _lastActivityMs > AutoHideMs)
                    {
                        HideChrome();
                    }
                }
            }
        }

        private void UpdateProgressUi(bool force)
        {
            MediaItem it = CurrentItem;
            if (it == null) return;
            double pos = 0, dur = 0;
            if (_isImage)
            {
                dur = Math.Max(1, _imageDuration);
                pos = _seeking ? _pendingSeekRatio * dur : _imageElapsed;
            }
            else
            {
                dur = _mediaDuration;
                if (_seeking) pos = _pendingSeekRatio * Math.Max(0, dur);
                else if (_mediaReady)
                {
                    pos = _lastKnownPos;
                    if (dur > 0 && pos > dur) pos = dur;
                }
            }
            if (pos < 0) pos = 0;
            double ratio = dur > 0 ? Math.Max(0, Math.Min(1, pos / dur)) : 0;
            _seekBar.SetRatio(ratio);
            if (!_seeking)
            {
                _curTime.Text = FormatUtil.Time(pos);
                _totalTime.Text = dur > 0.001 ? FormatUtil.Time(dur) : "--:--";
            }
            if (_subView != null) UpdateSubtitles(pos);
            UpdateAudioInfo(force);
        }

        private void UpdateAudioInfo(bool force)
        {
            if (!_audioModeActive || !_mediaReady) return;
            MediaItem it = CurrentItem;
            if (it == null) return;
            double pos = _seeking ? _pendingSeekRatio * _mediaDuration : _lastKnownPos;
            string sub = "音频 · " + it.Extension;
            if (_mediaDuration > 0.05) sub += "    " + FormatUtil.Time(pos) + " / " + FormatUtil.Time(_mediaDuration);
            else sub += "    正在播放";
            string key = it.Path + "|" + it.Extension + "|" + sub + "|" + (_isPlaying ? "1" : "0");
            if (!force && key == _audioInfoKey) return;
            _audioInfoKey = key;
            _audioStage.SetInfo(it.FileName, it.Extension, sub, _isPlaying);
        }

        // ============================ 设置保存 ============================

        // 判断依赖对象是否位于指定祖先之内（用于判断点击是否落在字幕面板内）
        private static bool IsDescendantOf(DependencyObject d, DependencyObject ancestor)
        {
            if (d == null || ancestor == null) return false;
            int guard = 0;
            while (d != null && guard++ < 64)
            {
                if (ReferenceEquals(d, ancestor)) return true;
                DependencyObject p = null;
                try { p = VisualTreeHelper.GetParent(d); } catch { }
                if (p == null) { try { p = LogicalTreeHelper.GetParent(d); } catch { } }
                d = p;
            }
            return false;
        }

        private void SaveSettings()
        {
            _settings.SubOn = _subEnabled;
            _settings.Volume = _volume > 0 ? _volume : (_volumeBeforeMute > 0 ? _volumeBeforeMute : 50);
            _settings.SlideshowSeconds = _slideshowSeconds;
            _settings.Mode = _mode;
            _settings.PlaylistOpen = _playlistRequested;
            if (_isFullscreen)
            {
                _settings.Width = Math.Max(MinWidth, _restoreWidth);
                _settings.Height = Math.Max(MinHeight, _restoreHeight);
                _settings.Left = _restoreLeft;
                _settings.Top = _restoreTop;
            }
            else if (_isMaximized)
            {
                _settings.Width = Math.Max(MinWidth, _normalWidth);
                _settings.Height = Math.Max(MinHeight, _normalHeight);
                _settings.Left = _normalLeft;
                _settings.Top = _normalTop;
            }
            else
            {
                _settings.Width = Math.Max(MinWidth, Width);
                _settings.Height = Math.Max(MinHeight, Height);
                _settings.Left = Left;
                _settings.Top = Top;
            }
            _settings.Save();
        }
    }
}
