using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Wattrunner
{
    /// <summary>Llamadas directas a Windows.</summary>
    internal static class Native
    {
        // ---------- Ventana ----------
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hwnd, int cmd);

        // ---------- Ventanas abiertas ----------
        public delegate bool EnumProc(IntPtr hwnd, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int GetWindowTextLengthW(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr hwnd, StringBuilder sb, int max);

        // ---------- Procesos ----------
        [DllImport("ntdll.dll")]
        public static extern int NtQuerySystemInformation(int cls, IntPtr buffer, int length, out int needed);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE { public int cb; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString; public int StateFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID, DeviceKey; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string device, uint index, ref DISPLAY_DEVICE d, uint flags);
        /// <summary>Los nombres de las gráficas que tienen alguna pantalla encendida.</summary>
        public static HashSet<string> CardsWithScreen()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (uint i = 0; ; i++)
            {
                var d = new DISPLAY_DEVICE(); d.cb = Marshal.SizeOf(d);
                if (!EnumDisplayDevicesW(null, i, ref d, 0)) return set;
                if ((d.StateFlags & 1) != 0) set.Add(d.DeviceString.Trim());
            }
        }
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, StringBuilder sb, ref int size);

        // ---------- Memoria y topología ----------
        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetLogicalProcessorInformationEx(int relation, IntPtr buffer, ref int length);

        // ---------- Discos ----------
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool DeviceIoControl(IntPtr h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr ov);

        /// <summary>Modelo de \\.\PhysicalDriveN. No necesita permisos de administrador.</summary>
        public static string DiskModel(int index)
        {
            IntPtr h = CreateFileW(@"\\.\PhysicalDrive" + index, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h == new IntPtr(-1)) return null;
            try
            {
                var q = new byte[12];            // StorageDeviceProperty / PropertyStandardQuery
                var o = new byte[1024];
                int n;
                if (!DeviceIoControl(h, 0x2D1400, q, q.Length, o, o.Length, out n, IntPtr.Zero)) return null;
                int off = BitConverter.ToInt32(o, 16); // ProductIdOffset
                if (off <= 0 || off >= n) return null;
                int end = Array.IndexOf(o, (byte)0, off);
                return Encoding.ASCII.GetString(o, off, Math.Max(0, end - off)).Trim();
            }
            finally { CloseHandle(h); }
        }

        /// <summary>Núcleos físicos: máscara de hilos lógicos y clase de eficiencia (mayor = más potente).</summary>
        public static List<KeyValuePair<ulong, int>> Cores()
        {
            var list = new List<KeyValuePair<ulong, int>>();
            int len = 0;
            GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref len);
            if (len <= 0) return list;
            IntPtr buf = Marshal.AllocHGlobal(len);
            try
            {
                if (!GetLogicalProcessorInformationEx(0, buf, ref len)) return list;
                int off = 0;
                while (off < len)
                {
                    int size = Marshal.ReadInt32(buf, off + 4);
                    int eff = Marshal.ReadByte(buf, off + 9);
                    ulong mask = (ulong)Marshal.ReadInt64(buf, off + 32);
                    list.Add(new KeyValuePair<ulong, int>(mask, eff));
                    if (size <= 0) break;
                    off += size;
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
            return list;
        }

        /// <summary>PIDs que tienen al menos una ventana normal en pantalla o minimizada.</summary>
        public static HashSet<int> PidsWithWindows()
        {
            var set = new HashSet<int>();
            var cls = new StringBuilder(64);
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h) || GetWindowTextLengthW(h) == 0) return true;
                if (GetWindow(h, 4) != IntPtr.Zero) return true;                         // tiene dueño: diálogo
                if ((GetWindowLongPtr(h, -20).ToInt64() & 0x80) != 0) return true;       // WS_EX_TOOLWINDOW
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                cls.Clear(); GetClassNameW(h, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW") return true;                       // escritorio
                int pid; GetWindowThreadProcessId(h, out pid);
                if (c == "ApplicationFrameWindow")
                {
                    // Apps de la Store: la ventana es de ApplicationFrameHost, la app real está dentro.
                    int host = pid;
                    EnumChildWindows(h, (ch, l2) =>
                    {
                        int p2; GetWindowThreadProcessId(ch, out p2);
                        if (p2 != host) { set.Add(p2); return false; }
                        return true;
                    }, IntPtr.Zero);
                    return true;
                }
                set.Add(pid);
                return true;
            }, IntPtr.Zero);
            return set;
        }
    }
}
