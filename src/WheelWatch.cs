using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Wattrunner
{
    /// <summary>
    /// Wallpaper Engine no pasa la rueda del ratón a los fondos. Mientras el fondo avisa de que el ratón
    /// está sobre una lista, se escucha la rueda y se le reenvía. El resto del tiempo no se escucha nada.
    /// </summary>
    internal sealed class WheelWatch : NativeWindow, IDisposable
    {
        const int WmInput = 0xFF, InputSink = 0x100, Remove = 1;
        readonly Monitor monitor;
        readonly Timer expiry = new Timer { Interval = 10000 };
        bool on;

        public WheelWatch(Monitor monitor)
        {
            this.monitor = monitor;
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) });     // ventana solo para mensajes
            expiry.Tick += (o, e) => Set(false);
        }

        /// <summary>El fondo lo repite cada pocos segundos; si calla o una ventana tapa el escritorio, se deja de escuchar.</summary>
        public void Watch(bool want)
        {
            want = want && OverDesktop();
            expiry.Stop(); if (want) expiry.Start();
            Set(want);
        }

        void Set(bool want)
        {
            if (!want) expiry.Stop();
            if (want == on) return;
            var d = new[] { new Device { page = 1, usage = 2, flags = want ? InputSink : Remove, window = want ? Handle : IntPtr.Zero } };
            if (RegisterRawInputDevices(d, 1, Marshal.SizeOf(typeof(Device)))) on = want;
            else Log.Write("Rueda del ratón en el fondo", new Win32Exception());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmInput && on)
            {
                var buf = new byte[64]; int size = buf.Length, head = 8 + 2 * IntPtr.Size;
                int n = GetRawInputData(m.LParam, 0x10000003, buf, ref size, head);
                if (n >= head + 8 && BitConverter.ToInt32(buf, 0) == 0 && (BitConverter.ToUInt16(buf, head + 4) & 0x400) != 0 && OverDesktop())
                    monitor.Emit(new { type = "wheel", d = (int)BitConverter.ToInt16(buf, head + 6) });
            }
            base.WndProc(ref m);
        }

        static bool OverDesktop()
        {
            Point p; if (!GetCursorPos(out p)) return false;
            var name = new StringBuilder(64);
            GetClassName(GetAncestor(WindowFromPoint(p), 2), name, name.Capacity);
            string s = name.ToString(); return s == "Progman" || s == "WorkerW";
        }

        public void Dispose() { Set(false); expiry.Dispose(); DestroyHandle(); }

        [StructLayout(LayoutKind.Sequential)] struct Device { public ushort page, usage; public int flags; public IntPtr window; }
        [StructLayout(LayoutKind.Sequential)] struct Point { public int x, y; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(Device[] d, int n, int size);
        [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr h, int cmd, byte[] data, ref int size, int header);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
    }
}
