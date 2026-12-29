using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;

namespace PurePlay
{
    /// <summary>
    /// 内嵌播放引擎（libmpv-2.dll）的加载器 —— 单文件绿色便携：
    /// 1) exe 同目录若已有 libmpv-2.dll（旧的“exe + dll”分发方式），优先直接使用；
    /// 2) 否则把编译时压缩内嵌在 exe 资源里的 libmpv-2.dll.gz 解压到本机缓存目录
    ///    %LOCALAPPDATA%\PurePlay\runtime\&lt;引擎版本&gt;\libmpv-2.dll（只解压一次），再按完整路径 LoadLibrary。
    /// 这样单独拷贝 PurePlay.exe 到任意位置都能直接播放，不需要额外携带任何文件。
    /// </summary>
    public static class EngineLoader
    {
        private const string ResourceName = "libmpv-2.dll.gz";
        private const string DllName = "libmpv-2.dll";
        // 内嵌引擎版本标识：更换 libmpv-2.dll 时同步修改，旧的解压缓存会自动失效、重新解压
        private const string EngineVersion = "mpv-x64-a";
        private const long MinValidSize = 50L * 1024 * 1024;

        private static bool _tried;
        private static IntPtr _module;

        /// <summary>实际加载的 libmpv-2.dll 路径（同目录或缓存目录）</summary>
        public static string EnginePath { get; private set; }
        /// <summary>加载失败原因</summary>
        public static string Error { get; private set; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string lpLibFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectoryW(string lpPathName);

        public static bool EnsureLoaded()
        {
            if (_tried) return _module != IntPtr.Zero;
            _tried = true;
            try
            {
                // 1) exe 同目录的 libmpv-2.dll 优先
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string beside = Path.Combine(baseDir, DllName);
                if (File.Exists(beside))
                {
                    try { SetDllDirectoryW(baseDir); } catch { }
                    IntPtr h0 = LoadLibraryW(beside);
                    if (h0 != IntPtr.Zero)
                    {
                        _module = h0;
                        EnginePath = beside;
                        return true;
                    }
                }

                // 2) 解压内嵌引擎到本机缓存目录后加载
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PurePlay", "runtime", EngineVersion);
                string dll = Path.Combine(dir, DllName);
                if (!IsValidDll(dll))
                {
                    Directory.CreateDirectory(dir);
                    ExtractFromResource(dll);
                }
                if (!IsValidDll(dll))
                {
                    Error = "解压内嵌播放引擎失败";
                    return false;
                }
                try { SetDllDirectoryW(dir); } catch { }
                IntPtr h = LoadLibraryW(dll);
                if (h == IntPtr.Zero)
                {
                    Error = "无法加载播放引擎（系统错误码 " + Marshal.GetLastWin32Error() + "）";
                    return false;
                }
                _module = h;
                EnginePath = dll;
                return true;
            }
            catch (Exception ex)
            {
                Error = "初始化播放引擎失败：" + ex.Message;
                return false;
            }
        }

        private static bool IsValidDll(string path)
        {
            try
            {
                if (!File.Exists(path)) return false;
                return new FileInfo(path).Length >= MinValidSize;
            }
            catch { return false; }
        }

        private static void ExtractFromResource(string dllPath)
        {
            Assembly asm = typeof(EngineLoader).Assembly;
            using (Stream res = asm.GetManifestResourceStream(ResourceName))
            {
                if (res == null) throw new InvalidOperationException("程序中未找到内嵌的播放引擎资源");
                string tmp = dllPath + "." + System.Diagnostics.Process.GetCurrentProcess().Id + ".tmp";
                try
                {
                    using (Stream gz = new GZipStream(res, CompressionMode.Decompress))
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                    {
                        gz.CopyTo(fs, 1 << 20);
                    }
                    if (!IsValidDll(tmp)) throw new IOException("解压后的引擎文件不完整");
                    // 原子替换：同名目标已存在（例如另一个实例刚解压完）时直接覆盖，失败但文件有效则忽略
                    try
                    {
                        if (File.Exists(dllPath)) File.Delete(dllPath);
                        File.Move(tmp, dllPath);
                    }
                    catch
                    {
                        if (!IsValidDll(dllPath)) throw;
                    }
                }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
            }
        }
    }
}