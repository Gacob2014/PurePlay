using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace PurePlay
{
    [StructLayout(LayoutKind.Sequential)] public struct POINTL_Drop { public int x; public int y; }

    // 叠加层窗口（AllowsTransparency 分层窗口）上的原生 OLE 放置目标。
    // 主窗口被叠加层整块遮住，WPF 自带的 DragEnter/Drop 在该分层窗口上收不到系统拖放，故直接向叠加层 HWND 注册 IDropTarget。
    // 注意：不能用 [ComImport]（只能用于导入，托管类无法借此生成 CCW，OLE 的 QI 会失败导致拖放收不到回调）
    [ComVisible(true)]
    [Guid("00000122-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDropTarget
    {
        [PreserveSig] int DragEnter([MarshalAs(UnmanagedType.Interface)] IDataObject pDataObj, uint grfKeyState, POINTL_Drop pt, ref uint pdwEffect);
        [PreserveSig] int DragOver(uint grfKeyState, POINTL_Drop pt, ref uint pdwEffect);
        [PreserveSig] int DragLeave();
        [PreserveSig] int Drop([MarshalAs(UnmanagedType.Interface)] IDataObject pDataObj, uint grfKeyState, POINTL_Drop pt, ref uint pdwEffect);
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class OleDropTarget : IDropTarget
    {
        private const uint CF_HDROP = 15;
        private const uint DVASPECT_CONTENT = 1;
        private const int TYMED_HGLOBAL = 1;
        private const uint DROPEFFECT_NONE = 0;
        private const uint DROPEFFECT_COPY = 1;

        private readonly Action _onEnter;
        private readonly Action _onLeave;
        private readonly Action<int, int> _onOver;
        private readonly Action<string[], int, int> _onDrop;
        public OleDropTarget(Action onEnter, Action onLeave, Action<int, int> onOver, Action<string[], int, int> onDrop)
        {
            _onEnter = onEnter;
            _onLeave = onLeave;
            _onOver = onOver;
            _onDrop = onDrop;
        }

        private static FORMATETC MakeFormat()
        {
            FORMATETC fmt = new FORMATETC();
            fmt.cfFormat = (short)CF_HDROP;
            fmt.ptd = IntPtr.Zero;
            fmt.dwAspect = (DVASPECT)DVASPECT_CONTENT;
            fmt.lindex = -1;
            fmt.tymed = (TYMED)TYMED_HGLOBAL;
            return fmt;
        }

        private static List<string> ReadFiles(IDataObject data)
        {
            List<string> list = new List<string>();
            if (data == null) return list;
            FORMATETC fmt = MakeFormat();
            STGMEDIUM stg;
            try { data.GetData(ref fmt, out stg); }
            catch { return list; }
            try
            {
                IntPtr hDrop = stg.unionmember;
                if (hDrop == IntPtr.Zero) return list;
                uint count = DragQueryFileW(hDrop, 0xFFFFFFFF, null, 0);
                for (uint i = 0; i < count; i++)
                {
                    uint len = DragQueryFileW(hDrop, i, null, 0);
                    if (len == 0) continue;
                    StringBuilder sb = new StringBuilder((int)len + 2);
                    DragQueryFileW(hDrop, i, sb, (uint)sb.Capacity);
                    string s = sb.ToString();
                    if (s.Length > 0) list.Add(s);
                }
            }
            finally { ReleaseStgMedium(ref stg); }
            return list;
        }

        private static bool HasFiles(IDataObject data)
        {
            if (data == null) return false;
            FORMATETC fmt = MakeFormat();
            STGMEDIUM stg;
            try { data.GetData(ref fmt, out stg); }
            catch { return false; }
            bool ok = stg.unionmember != IntPtr.Zero;
            try { ReleaseStgMedium(ref stg); } catch { }
            return ok;
        }

        int IDropTarget.DragEnter(IDataObject pDataObj, uint grfKeyState, POINTL_Drop pt, ref uint pdwEffect)
        {
            try
            {
                if (HasFiles(pDataObj))
                {
                    pdwEffect = DROPEFFECT_COPY;
                    if (_onEnter != null) _onEnter();
                }
                else pdwEffect = DROPEFFECT_NONE;
            }
            catch { pdwEffect = DROPEFFECT_NONE; }
            return 0;
        }

        int IDropTarget.DragOver(uint grfKeyState, POINTL_Drop pt, ref uint pdwEffect)
        {
            if (pdwEffect != 0) pdwEffect = DROPEFFECT_COPY;
            try { if (_onOver != null) _onOver(pt.x, pt.y); } catch { }
            return 0;
        }

        int IDropTarget.DragLeave()
        {
            try { if (_onLeave != null) _onLeave(); } catch { }
            return 0;
        }

        int IDropTarget.Drop(IDataObject pDataObj, uint grfKeyState, POINTL_Drop pt, ref uint pdwEffect)
        {
            try
            {
                List<string> files = ReadFiles(pDataObj);
                if (files.Count > 0)
                {
                    pdwEffect = DROPEFFECT_COPY;
                    if (_onDrop != null) _onDrop(files.ToArray(), pt.x, pt.y);
                }
                else pdwEffect = DROPEFFECT_NONE;
            }
            catch { pdwEffect = DROPEFFECT_NONE; }
            return 0;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint DragQueryFileW(IntPtr hDrop, uint iFile, StringBuilder lpszFile, uint cch);

        [DllImport("ole32.dll")]
        private static extern void ReleaseStgMedium(ref STGMEDIUM pmedium);
    }
}

