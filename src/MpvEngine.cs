// PurePlay - 播放引擎（libmpv / mpv）
// 通过 libmpv-2.dll 把视频输出（vo=gpu + d3d11）直接渲染到宿主窗口给出的子窗口（wid）中；
// 音频由 mpv 输出到系统声卡。覆盖 H.264 / H.265(HEVC) / MPEG1/2/4 / MJPEG / VP8 / VP9 / AV1 等视频，
// 以及 MKV / MP4 / AVI / MPEG / FLV / WebM / OGG / MP3 / AAC / FLAC / WAV / Opus 等封装与音频。
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace PurePlay
{
    public sealed class MpvEngine : IDisposable
    {
        private const string Dll = "libmpv-2.dll";

        // ---- mpv_format ----
        private const int MPV_FORMAT_STRING = 1;
        private const int MPV_FORMAT_FLAG = 3;
        private const int MPV_FORMAT_INT64 = 4;
        private const int MPV_FORMAT_DOUBLE = 5;

        // ---- mpv_event_id ----
        private const int MPV_EVENT_NONE = 0;
        private const int MPV_EVENT_LOG_MESSAGE = 2;
        private const int MPV_EVENT_END_FILE = 7;
        private const int MPV_EVENT_FILE_LOADED = 8;

        // ---- MPV_END_FILE_REASON ----
        public const int END_REASON_EOF = 0;
        public const int END_REASON_STOP = 2;
        public const int END_REASON_QUIT = 3;
        public const int END_REASON_ERROR = 4;

        [StructLayout(LayoutKind.Sequential)]
        private struct MpvEvent
        {
            public int event_id;
            public int error;
            public ulong user_data;
            public IntPtr data;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MpvEventEndFile
        {
            public int reason;
            public int error;
            public long playlist_entry_id;
            public long playlist_insert_id;
            public int playlist_insert_num_entries;
        }

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr mpv_create();

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int mpv_initialize(IntPtr ctx);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern void mpv_terminate_destroy(IntPtr ctx);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int mpv_set_option_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPStr)] string name, [MarshalAs(UnmanagedType.LPStr)] string data);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_set_property")]
        private static extern int mpv_set_property_flag(IntPtr ctx, [MarshalAs(UnmanagedType.LPStr)] string name, int format, ref int data);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_set_property")]
        private static extern int mpv_set_property_double(IntPtr ctx, [MarshalAs(UnmanagedType.LPStr)] string name, int format, ref double data);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_set_property")]
        private static extern int mpv_set_property_int64(IntPtr ctx, [MarshalAs(UnmanagedType.LPStr)] string name, int format, ref long data);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_get_property")]
        private static extern int mpv_get_property_double(IntPtr ctx, [MarshalAs(UnmanagedType.LPStr)] string name, int format, out double data);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_get_property")]
        private static extern int mpv_get_property_int64(IntPtr ctx, [MarshalAs(UnmanagedType.LPStr)] string name, int format, out long data);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_get_property")]
        private static extern int mpv_get_property_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPStr)] string name, int format, out IntPtr data);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_get_property")]
        private static extern int mpv_get_property_flag(IntPtr ctx, [MarshalAs(UnmanagedType.LPStr)] string name, int format, out int data);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern void mpv_free(IntPtr data);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int mpv_command(IntPtr ctx, IntPtr[] args);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr mpv_wait_event(IntPtr ctx, double timeout);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern void mpv_wakeup(IntPtr ctx);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int mpv_request_log_messages(IntPtr ctx, [MarshalAs(UnmanagedType.LPStr)] string minLevel);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr mpv_error_string(int error);

        // ---------- 事件（在 UI 线程调用 PollEvents 时同步触发） ----------
        public event Action FileLoaded;
        public event Action<int, int> EndFile;       // (reason, errorCode)
        public event Action<string> LogMessage;

        private IntPtr _mpv = IntPtr.Zero;
        private bool _disposed;

        public bool IsReady { get { return _mpv != IntPtr.Zero && !_disposed; } }
        public string LastError { get; private set; }

        public static string LoadError { get; private set; }

        private static IntPtr AllocUtf8(string s)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(s ?? "");
            IntPtr p = Marshal.AllocHGlobal(bytes.Length + 1);
            Marshal.Copy(bytes, 0, p, bytes.Length);
            Marshal.WriteByte(p, bytes.Length, 0);
            return p;
        }

        private static string ErrStr(int code)
        {
            try
            {
                IntPtr p = mpv_error_string(code);
                return p != IntPtr.Zero ? Marshal.PtrToStringAnsi(p) : ("error " + code);
            }
            catch { return "error " + code; }
        }

        /// <summary>初始化 mpv，并把视频画面嵌入宿主窗口 hostHwnd（mpv 会在其中创建渲染子窗口）。</summary>
        public bool Initialize(double initialVolume, IntPtr hostHwnd)
        {
            try
            {
                // 加载播放引擎：优先 exe 同目录的 libmpv-2.dll，没有则自动解压 exe 内嵌的单文件引擎
                if (!EngineLoader.EnsureLoaded())
                {
                    LastError = EngineLoader.Error ?? "无法加载播放引擎 libmpv-2.dll";
                    LoadError = LastError;
                    return false;
                }
                _mpv = mpv_create();
                if (_mpv == IntPtr.Zero) { LastError = "无法创建 mpv 实例"; LoadError = LastError; return false; }
                if (hostHwnd == IntPtr.Zero) { LastError = "宿主窗口无效"; LoadError = LastError; return false; }

                SetOpt("config", "no");
                SetOpt("terminal", "no");
                SetOpt("input-default-bindings", "no");
                SetOpt("input-vo-keyboard", "no");
                SetOpt("osc", "no");
                SetOpt("osd-level", "0");
                SetOpt("osd-bar", "no");
                // 字幕由程序自己解析并在叠加层上绘制（支持投影与两组同显），关闭 mpv 自带字幕渲染，避免重复显示
                SetOpt("sub-auto", "no");
                SetOpt("sub-visibility", "no");
                SetOpt("sid", "no");
                SetOpt("idle", "yes");
                SetOpt("keep-open", "no");
                SetOpt("audio-display", "no");
                SetOpt("load-scripts", "no");
                SetOpt("ytdl", "no");
                SetOpt("hr-seek", "yes");
                SetOpt("volume-max", "100");
                SetOpt("audio-client-name", "PurePlay");
                SetOpt("hwdec", "auto-safe");
                SetOpt("volume", ((int)Math.Max(0, Math.Min(100, initialVolume))).ToString());
                // 视频输出到宿主窗口的子窗口（d3d11 渲染，自动等比适配并居中）
                SetOpt("wid", hostHwnd.ToInt64().ToString());
                SetOpt("vo", "gpu");
                SetOpt("gpu-api", "d3d11");
                SetOpt("gpu-context", "d3d11");
                SetOpt("keepaspect", "yes");

                int rc = mpv_initialize(_mpv);
                if (rc < 0) { LastError = "mpv 初始化失败：" + ErrStr(rc); LoadError = LastError; return false; }
                try { mpv_request_log_messages(_mpv, "warn"); } catch { }
                return true;
            }
            catch (Exception ex)
            {
                LastError = "加载播放引擎失败：" + ex.Message;
                LoadError = LastError;
                return false;
            }
        }

        private void SetOpt(string name, string value)
        {
            try { mpv_set_option_string(_mpv, name, value); } catch { }
        }

        // ---------- 播放控制 ----------

        public void LoadFile(string path)
        {
            if (_mpv == IntPtr.Zero) return;
            Command("loadfile", path, "replace");
        }

        public void Stop()
        {
            if (_mpv == IntPtr.Zero) return;
            Command("stop");
        }

        public void SetPause(bool paused)
        {
            if (_mpv == IntPtr.Zero) return;
            int v = paused ? 1 : 0;
            mpv_set_property_flag(_mpv, "pause", MPV_FORMAT_FLAG, ref v);
        }

        public void SetVolume(double percent)
        {
            if (_mpv == IntPtr.Zero) return;
            double v = percent;
            mpv_set_property_double(_mpv, "volume", MPV_FORMAT_DOUBLE, ref v);
        }

        public void SetMute(bool mute)
        {
            if (_mpv == IntPtr.Zero) return;
            int v = mute ? 1 : 0;
            mpv_set_property_flag(_mpv, "mute", MPV_FORMAT_FLAG, ref v);
        }

        public void SeekAbsolute(double seconds)
        {
            if (_mpv == IntPtr.Zero) return;
            if (seconds < 0) seconds = 0;
            Command("seek", seconds.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture), "absolute", "exact");
        }

        public double GetTimePos()
        {
            if (_mpv == IntPtr.Zero) return -1;
            double v;
            if (mpv_get_property_double(_mpv, "time-pos", MPV_FORMAT_DOUBLE, out v) < 0) return -1;
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) return -1;
            return v;
        }

        public double GetDuration()
        {
            if (_mpv == IntPtr.Zero) return -1;
            double v;
            if (mpv_get_property_double(_mpv, "duration", MPV_FORMAT_DOUBLE, out v) < 0) return -1;
            if (double.IsNaN(v) || double.IsInfinity(v) || v <= 0) return -1;
            return v;
        }

        /// <summary>返回视频显示尺寸（已考虑旋转与像素宽高比）；纯音频文件返回 false。</summary>
        public bool TryGetVideoSize(out int w, out int h)
        {
            w = 0; h = 0;
            if (_mpv == IntPtr.Zero) return false;
            long v;
            if (mpv_get_property_int64(_mpv, "dwidth", MPV_FORMAT_INT64, out v) >= 0 && v > 0) w = (int)v;
            if (mpv_get_property_int64(_mpv, "dheight", MPV_FORMAT_INT64, out v) >= 0 && v > 0) h = (int)v;
            if (w <= 0 || h <= 0)
            {
                w = 0; h = 0;
                if (mpv_get_property_int64(_mpv, "width", MPV_FORMAT_INT64, out v) >= 0 && v > 0) w = (int)v;
                if (mpv_get_property_int64(_mpv, "height", MPV_FORMAT_INT64, out v) >= 0 && v > 0) h = (int)v;
            }
            return w > 0 && h > 0;
        }

        // ---------- 视频缩放（消除画面边缘的 1 像素黑线） ----------
        // mpv 的 video-zoom 以 2 为底的对数计量：值 1.0 表示放大 2 倍，0 表示不缩放。
        public void SetVideoZoom(double log2Zoom)
        {
            if (_mpv == IntPtr.Zero) return;
            double v = log2Zoom;
            mpv_set_property_double(_mpv, "video-zoom", MPV_FORMAT_DOUBLE, ref v);
        }

        // ---------- 音轨（多语言配音） ----------
        public sealed class AudioTrack
        {
            public int Id;
            public string Title;
            public string Lang;
            public string Codec;
            public int Channels;
            public bool IsDefault;
            public bool IsSelected;
        }

        private static string PtrUtf8(IntPtr p)
        {
            if (p == IntPtr.Zero) return null;
            int len = 0;
            while (Marshal.ReadByte(p, len) != 0) len++;
            byte[] buf = new byte[len];
            if (len > 0) Marshal.Copy(p, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        private string GetPropertyString(string name)
        {
            if (_mpv == IntPtr.Zero) return null;
            IntPtr p;
            if (mpv_get_property_string(_mpv, name, MPV_FORMAT_STRING, out p) < 0 || p == IntPtr.Zero) return null;
            try { return PtrUtf8(p); }
            finally { mpv_free(p); }
        }

        private long GetPropertyInt(string name, long def)
        {
            if (_mpv == IntPtr.Zero) return def;
            long v;
            if (mpv_get_property_int64(_mpv, name, MPV_FORMAT_INT64, out v) < 0) return def;
            return v;
        }

        private bool GetPropertyFlag(string name)
        {
            if (_mpv == IntPtr.Zero) return false;
            int v;
            if (mpv_get_property_flag(_mpv, name, MPV_FORMAT_FLAG, out v) < 0) return false;
            return v != 0;
        }

        private double GetPropertyDouble(string name, double def)
        {
            if (_mpv == IntPtr.Zero) return def;
            double v;
            if (mpv_get_property_double(_mpv, name, MPV_FORMAT_DOUBLE, out v) < 0) return def;
            if (double.IsNaN(v) || double.IsInfinity(v)) return def;
            return v;
        }

        // ---------- 文件详情（文件大小、分辨率、帧率、时长、编码、码率等） ----------
        public sealed class MediaInfo
        {
            public string FileFormat;      // 容器格式（FFmpeg 长名，如 "matroska,webm"）
            public string VideoCodec;      // 视频编码
            public int Width;              // 显示宽度（已考虑旋转与像素宽高比）
            public int Height;
            public double Fps;             // 帧率
            public double VideoBitrate;    // bit/s
            public string AudioCodec;      // 音频编码
            public int AudioChannels;
            public int AudioSampleRate;    // Hz
            public double AudioBitrate;    // bit/s
        }

        public MediaInfo GetMediaInfo()
        {
            MediaInfo info = new MediaInfo();
            if (_mpv == IntPtr.Zero) return info;
            info.FileFormat = GetPropertyString("file-format");
            info.VideoCodec = GetPropertyString("video-codec");
            int w = 0, h = 0;
            if (TryGetVideoSize(out w, out h)) { info.Width = w; info.Height = h; }
            info.Fps = GetPropertyDouble("container-fps", 0);
            if (info.Fps <= 0) info.Fps = GetPropertyDouble("estimated-vf-fps", 0);
            info.VideoBitrate = GetPropertyDouble("video-bitrate", 0);
            info.AudioCodec = GetPropertyString("audio-codec");
            info.AudioChannels = (int)GetPropertyInt("audio-params/channel-count", 0);
            info.AudioSampleRate = (int)GetPropertyInt("audio-params/samplerate", 0);
            info.AudioBitrate = GetPropertyDouble("audio-bitrate", 0);
            return info;
        }

        /// <summary>枚举当前文件内全部音频轨（按容器内顺序）。</summary>
        public List<AudioTrack> GetAudioTracks()
        {
            List<AudioTrack> list = new List<AudioTrack>();
            if (_mpv == IntPtr.Zero) return list;
            long count = GetPropertyInt("track-list/count", 0);
            for (int i = 0; i < count && i < 64; i++)
            {
                string type = GetPropertyString("track-list/" + i + "/type");
                if (type != "audio") continue;
                AudioTrack t = new AudioTrack();
                t.Id = (int)GetPropertyInt("track-list/" + i + "/id", 0);
                if (t.Id <= 0) continue;
                t.Title = GetPropertyString("track-list/" + i + "/title");
                t.Lang = GetPropertyString("track-list/" + i + "/lang");
                t.Codec = GetPropertyString("track-list/" + i + "/codec");
                t.Channels = (int)GetPropertyInt("track-list/" + i + "/demux-channel-count", 0);
                t.IsDefault = GetPropertyFlag("track-list/" + i + "/default");
                t.IsSelected = GetPropertyFlag("track-list/" + i + "/selected");
                list.Add(t);
            }
            return list;
        }

        /// <summary>选择音轨：aid 为音轨 id，或 "auto" 恢复文件默认音轨。返回 mpv 错误码（>=0 成功）。</summary>
        public int SetAudioTrack(string aid)
        {
            if (_mpv == IntPtr.Zero) return -1;
            int id;
            if (int.TryParse(aid, out id))
            {
                long v = id;
                return mpv_set_property_int64(_mpv, "aid", MPV_FORMAT_INT64, ref v);
            }
            return Command("set", "aid", aid ?? "auto");
        }

        private int Command(params string[] args)
        {
            IntPtr[] arr = new IntPtr[args.Length + 1];
            try
            {
                for (int i = 0; i < args.Length; i++) arr[i] = AllocUtf8(args[i]);
                arr[args.Length] = IntPtr.Zero;
                return mpv_command(_mpv, arr);
            }
            finally
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (arr[i] != IntPtr.Zero) Marshal.FreeHGlobal(arr[i]);
                }
            }
        }

        /// <summary>在 UI 线程轮询 mpv 事件队列并派发。</summary>
        public void PollEvents()
        {
            if (_mpv == IntPtr.Zero || _disposed) return;
            for (int guard = 0; guard < 200; guard++)
            {
                IntPtr evPtr = mpv_wait_event(_mpv, 0);
                if (evPtr == IntPtr.Zero) break;
                MpvEvent ev = (MpvEvent)Marshal.PtrToStructure(evPtr, typeof(MpvEvent));
                if (ev.event_id == MPV_EVENT_NONE) break;
                if (ev.event_id == MPV_EVENT_FILE_LOADED)
                {
                    Action h = FileLoaded;
                    if (h != null) { try { h(); } catch (Exception ex) { Diag.Log("MPV_LOADED_HANDLER_ERR {0}", ex.Message); } }
                }
                else if (ev.event_id == MPV_EVENT_END_FILE)
                {
                    int reason = 0, error = 0;
                    if (ev.data != IntPtr.Zero)
                    {
                        MpvEventEndFile ef = (MpvEventEndFile)Marshal.PtrToStructure(ev.data, typeof(MpvEventEndFile));
                        reason = ef.reason; error = ef.error;
                    }
                    Action<int, int> h = EndFile;
                    if (h != null) { try { h(reason, error); } catch (Exception ex) { Diag.Log("MPV_ENDFILE_HANDLER_ERR {0}", ex.Message); } }
                }
                else if (ev.event_id == MPV_EVENT_LOG_MESSAGE)
                {
                    try
                    {
                        if (ev.data != IntPtr.Zero)
                        {
                            IntPtr textPtr = Marshal.ReadIntPtr(ev.data, IntPtr.Size * 2);
                            string text = textPtr != IntPtr.Zero ? Marshal.PtrToStringAnsi(textPtr) : "";
                            Action<string> h = LogMessage;
                            if (h != null) h(text);
                        }
                    }
                    catch { }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                if (_mpv != IntPtr.Zero)
                {
                    mpv_terminate_destroy(_mpv);
                    _mpv = IntPtr.Zero;
                }
            }
            catch { }
        }
    }
}