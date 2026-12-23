using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Wattrunner
{
    /// <summary>Un aparato USB o Bluetooth de los que hablan por mensajes (HID): ratones, concentradores, refrigeraciones, fuentes...</summary>
    internal sealed class HidInfo
    {
        /// <summary>Lo que ocupa cada tipo de mensaje, contando el número de informe. 0 = no usa ese tipo.</summary>
        public int Vid, Pid, In, Out, Feature; public string Path;

        static readonly object gate = new object(); static Dictionary<string, HidInfo> seen = new Dictionary<string, HidInfo>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Los que hay conectados. A cada uno se le miran los datos una sola vez: abrirlos todos cada poco costaría.</summary>
        public static List<HidInfo> All()
        {
            lock (gate)
            {
                var now = new Dictionary<string, HidInfo>(StringComparer.OrdinalIgnoreCase);
                foreach (string p in Devices.Paths(Guid.Empty)) { HidInfo d; if (!seen.TryGetValue(p, out d)) d = Look(p); if (d != null) now[p] = d; }
                seen = now; return now.Values.ToList();
            }
        }
        static HidInfo Look(string path)
        {
            // Sin pedir leer ni escribir: así se deja mirar aunque lo tenga otro
            using (var h = Devices.Open(path, 0, false))
            {
                if (h.IsInvalid) return null;
                var a = new Attributes { Size = Marshal.SizeOf(typeof(Attributes)) }; IntPtr parsed; if (!HidD_GetAttributes(h, ref a) || !HidD_GetPreparsedData(h, out parsed)) return null;
                try { Caps c; return HidP_GetCaps(parsed, out c) == 0x110000 ? new HidInfo { Path = path, Vid = a.Vendor, Pid = a.Product, In = c.In, Out = c.Out, Feature = c.Feature } : null; }
                finally { HidD_FreePreparsedData(parsed); }
            }
        }
        public string Product()
        {
            var b = new byte[254]; using (var h = Devices.Open(Path, 0, false)) if (h.IsInvalid || !HidD_GetProductString(h, b, b.Length)) return "";
            string s = Encoding.Unicode.GetString(b); int end = s.IndexOf('\0'); return (end < 0 ? s : s.Substring(0, end)).Trim();
        }

        [StructLayout(LayoutKind.Sequential)] struct Attributes { public int Size; public ushort Vendor, Product, Version; }
        [StructLayout(LayoutKind.Sequential)] struct Caps { public ushort Usage, Page, In, Out, Feature; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] Rest; }
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetAttributes(SafeFileHandle h, ref Attributes a);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, out Caps c);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetProductString(SafeFileHandle h, byte[] b, int n);
    }

    /// <summary>La conversación con un aparato HID. Lo que él manda le llega a todo el que lo tenga abierto. La usa un solo hilo.</summary>
    internal sealed class HidPipe : IDisposable
    {
        const int Pending = 997, Late = 500; readonly SafeFileHandle h; readonly int inMax; readonly ManualResetEvent done = new ManualResetEvent(false);
        public HidPipe(HidInfo d)
        {
            inMax = d.In; h = Devices.Open(d.Path, 0xC0000000, true); if (!h.IsInvalid) return;
            int e = Marshal.GetLastWin32Error(); done.Dispose(); throw new Win32Exception(e);
        }

        /// <summary>El siguiente mensaje, o null si no llega ninguno en ese tiempo.</summary>
        public byte[] Read(int ms) { if (inMax == 0) return null; var b = new byte[inMax]; int n; if (!Go(false, b, Math.Max(1, ms), out n) || n == 0) return null; if (n < b.Length) Array.Resize(ref b, n); return b; }
        public void Write(byte[] b) { int n; if (!Go(true, b, Late, out n)) throw new TimeoutException(); }

        bool Go(bool write, byte[] data, int ms, out int moved)
        {
            // Windows escribe en esta memoria mientras espera: no puede moverse, ni soltarse hasta que acabe o se cancele
            var pin = GCHandle.Alloc(data, GCHandleType.Pinned); IntPtr ov = Marshal.AllocHGlobal(32); moved = 0;
            try
            {
                for (int i = 0; i < 24; i += 8) Marshal.WriteInt64(ov, i, 0); done.Reset(); Marshal.WriteIntPtr(ov, 24, done.SafeWaitHandle.DangerousGetHandle());
                if (!(write ? WriteFile(h, pin.AddrOfPinnedObject(), data.Length, IntPtr.Zero, ov) : ReadFile(h, pin.AddrOfPinnedObject(), data.Length, IntPtr.Zero, ov)))
                {
                    int e = Marshal.GetLastWin32Error(); if (e != Pending) throw new Win32Exception(e);
                    if (!done.WaitOne(ms)) CancelIoEx(h, ov);
                }
                if (GetOverlappedResult(h, ov, out moved, true)) return true;      // también si llegó justo al cancelar
                int end = Marshal.GetLastWin32Error(); if (end == 995) return false; throw new Win32Exception(end);
            }
            finally { Marshal.FreeHGlobal(ov); pin.Free(); }
        }
        public void Dispose() { h.Dispose(); done.Dispose(); }

        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, IntPtr b, int n, IntPtr moved, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, IntPtr b, int n, IntPtr moved, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr ov, out int moved, bool wait);
    }

    /// <summary>La lista de aparatos conectados de una clase, según Windows.</summary>
    internal static class Devices
    {
        public static List<string> Paths(Guid kind)
        {
            var l = new List<string>(); if (kind == Guid.Empty) HidD_GetHidGuid(out kind);
            IntPtr set = SetupDiGetClassDevsW(ref kind, IntPtr.Zero, IntPtr.Zero, 0x12); if (set == new IntPtr(-1)) return l;      // solo los que están ahora
            try
            {
                var d = new Interface { Size = Marshal.SizeOf(typeof(Interface)) };
                for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref kind, i, ref d); i++)
                {
                    int need; SetupDiGetDeviceInterfaceDetailW(set, ref d, IntPtr.Zero, 0, out need, IntPtr.Zero); if (need < 6) continue;
                    IntPtr b = Marshal.AllocHGlobal(need);
                    try { Marshal.WriteInt32(b, 8); if (SetupDiGetDeviceInterfaceDetailW(set, ref d, b, need, out need, IntPtr.Zero)) l.Add(Marshal.PtrToStringUni(b + 4)); }
                    finally { Marshal.FreeHGlobal(b); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return l;
        }
        public static SafeFileHandle Open(string path, uint access, bool overlapped) { return CreateFileW(path, access, 3, IntPtr.Zero, 3, overlapped ? 0x40000000u : 0, IntPtr.Zero); }

        [StructLayout(LayoutKind.Sequential)] struct Interface { public int Size; public Guid Kind; public int Flags; public IntPtr Reserved; }
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevsW(ref Guid kind, IntPtr filter, IntPtr window, int flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid kind, int index, ref Interface d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref Interface d, IntPtr detail, int size, out int need, IntPtr info);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr template);
    }
}
