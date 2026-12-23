using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Wattrunner
{
    /// <summary>
    /// FPS de los juegos. Windows anuncia (ETW) cada fotograma que un programa manda a la pantalla; aquí solo se cuentan.
    /// No se entra en el juego ni se le pone nada encima. Hace falta ser administrador, y solo escucha mientras hay una partida.
    /// </summary>
    internal sealed class FrameWatch : IDisposable
    {
        public sealed class Reading { public double Fps, Low; }

        static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), D3d9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9"), Kernel = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
        static string Name { get { return Product.Id + "-FPS" + Program.Suffix; } }
        const long Second = 10000000, Keep = 10 * Second;

        sealed class Frames { public readonly Queue<long> App = new Queue<long>(), Kernel = new Queue<long>(); }
        readonly Dictionary<int, Frames> seen = new Dictionary<int, Frames>(); readonly object gate = new object();
        readonly Callback callback; ulong session, trace; bool on; DateTime retry = DateTime.MinValue;

        public FrameWatch() { callback = Event; }

        /// <summary>Se puede llamar en cada lectura: solo hace algo cuando cambia.</summary>
        public void Watch(bool want)
        {
            if (want == on || (want && DateTime.UtcNow < retry)) return;
            if (!want) { Stop(); return; }
            retry = DateTime.UtcNow.AddMinutes(2);
            if (!Program.IsAdmin) return;
            try { Start(); on = true; } catch (Exception ex) { Log.Write("No se pueden leer los FPS", ex); Stop(); }
        }

        /// <summary>FPS del último segundo y del 1 % de fotogramas más lentos de los últimos diez, o null si no está pintando.</summary>
        public Reading Read(Func<int, bool> mine)
        {
            long now = DateTime.UtcNow.ToFileTimeUtc(); Reading best = null;
            lock (gate)
                foreach (int pid in seen.Keys.ToList())
                {
                    var f = seen[pid]; Trim(f.App, now); Trim(f.Kernel, now);
                    if (f.App.Count + f.Kernel.Count == 0) { seen.Remove(pid); continue; }
                    if (!mine(pid)) continue;
                    var r = Measure((f.App.Count > 1 ? f.App : f.Kernel).ToArray(), now);      // Vulkan y OpenGL solo se ven desde el sistema
                    if (r != null && (best == null || r.Fps > best.Fps)) best = r;
                }
            return best;
        }

        static void Trim(Queue<long> q, long now) { while (q.Count > 0 && now - q.Peek() > Keep) q.Dequeue(); }

        internal static Reading Measure(long[] t, long now)
        {
            Array.Sort(t);      // cada núcleo entrega los suyos por separado
            if (t.Length < 3 || now - t[t.Length - 1] > 3 * Second) return null;      // Windows los entrega con hasta un segundo de retraso
            long end = t[t.Length - 1]; int i = t.Length - 1; while (i > 0 && end - t[i - 1] <= Second) i--;
            int n = t.Length - 1 - i; if (n < 1) { i--; n = 1; }
            var gaps = new long[t.Length - 1]; for (int k = 1; k < t.Length; k++) gaps[k - 1] = t[k] - t[k - 1];
            Array.Sort(gaps); long slow = Math.Max(1, gaps[Math.Min(gaps.Length - 1, (int)(gaps.Length * .99))]);
            return new Reading { Fps = n * (double)Second / Math.Max(1, end - t[i]), Low = (double)Second / slow };
        }

        void Event(IntPtr r)
        {
            // EVENT_RECORD de 64 bits: proceso en 12, hora en 16, proveedor en 24, número de suceso en 40
            int pid = Marshal.ReadInt32(r, 12); long at = Marshal.ReadInt64(r, 16); int first = Marshal.ReadInt32(r, 24), id = (ushort)Marshal.ReadInt16(r, 40);
            bool kernel = first == KernelId;
            if (!(kernel ? id == 184 : first == DxgiId ? id == 42 || id == 55 : first == D3d9Id && id == 1)) return;
            lock (gate)
            {
                Frames f; if (!seen.TryGetValue(pid, out f)) seen[pid] = f = new Frames();
                var q = kernel ? f.Kernel : f.App; q.Enqueue(at); if (q.Count > 20000) q.Dequeue();
            }
        }
        static readonly int DxgiId = BitConverter.ToInt32(Dxgi.ToByteArray(), 0), D3d9Id = BitConverter.ToInt32(D3d9.ToByteArray(), 0), KernelId = BitConverter.ToInt32(Kernel.ToByteArray(), 0);

        void Start()
        {
            IntPtr p = Properties(); IntPtr name = Marshal.StringToHGlobalUni(Name), log = Zero(448);
            try
            {
                ControlTrace(0, Name, p, 1); Marshal.FreeHGlobal(p); p = Properties();      // por si quedó una de un cierre brusco
                Check(StartTrace(out session, Name, p), "StartTrace");
                Enable(Dxgi, 0, 42, 55); Enable(D3d9, 0, 1); Enable(Kernel, 0x8000000, 184);
                Marshal.WriteIntPtr(log, 8, name); Marshal.WriteInt32(log, 28, 0x100 | 0x10000000); Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(callback));
                trace = OpenTrace(log); if (trace == ulong.MaxValue || trace == 0xFFFFFFFF) { trace = 0; Check(Marshal.GetLastWin32Error(), "OpenTrace"); }
                ulong mine = trace;
                new Thread(() => { try { ProcessTrace(new[] { mine }, 1, IntPtr.Zero, IntPtr.Zero); } catch (Exception ex) { Log.Write("Lectura de FPS", ex); } }) { IsBackground = true, Name = "FPS" }.Start();
            }
            finally { Marshal.FreeHGlobal(p); Marshal.FreeHGlobal(name); Marshal.FreeHGlobal(log); }
        }

        /// <summary>Pide a un proveedor solo los sucesos que interesan, para que contar no cueste nada.</summary>
        void Enable(Guid provider, ulong keyword, params ushort[] ids)
        {
            IntPtr f = Zero(4 + ids.Length * 2), d = Zero(16), e = Zero(48);
            try
            {
                Marshal.WriteByte(f, 0, 1); Marshal.WriteInt16(f, 2, (short)ids.Length); for (int i = 0; i < ids.Length; i++) Marshal.WriteInt16(f, 4 + i * 2, (short)ids[i]);
                Marshal.WriteInt64(d, 0, f.ToInt64()); Marshal.WriteInt32(d, 8, 4 + ids.Length * 2); Marshal.WriteInt32(d, 12, unchecked((int)0x80000200));
                Marshal.WriteInt32(e, 0, 2); Marshal.WriteIntPtr(e, 32, d); Marshal.WriteInt32(e, 40, 1);
                Check(EnableTraceEx2(session, ref provider, 1, 4, keyword, 0, 0, e), "EnableTraceEx2");
            }
            finally { Marshal.FreeHGlobal(f); Marshal.FreeHGlobal(d); Marshal.FreeHGlobal(e); }
        }

        void Stop()
        {
            on = false; lock (gate) seen.Clear();
            if (session != 0) { IntPtr p = Properties(); ControlTrace(session, null, p, 1); Marshal.FreeHGlobal(p); session = 0; }
            if (trace != 0) { CloseTrace(trace); trace = 0; }
        }
        public void Dispose() { Stop(); }

        static IntPtr Properties()
        {
            const int size = 120 + 512; IntPtr p = Zero(size);
            Marshal.WriteInt32(p, 0, size); Marshal.WriteInt32(p, 40, 1); Marshal.WriteInt32(p, 44, 0x20000);      // reloj QPC
            Marshal.WriteInt32(p, 48, 64); Marshal.WriteInt32(p, 64, 0x100); Marshal.WriteInt32(p, 68, 1); Marshal.WriteInt32(p, 116, 120);      // en directo, entrega cada segundo
            return p;
        }
        static IntPtr Zero(int n) { IntPtr p = Marshal.AllocHGlobal(n); Marshal.Copy(new byte[n], 0, p, n); return p; }
        static void Check(int code, string what) { if (code != 0) throw new System.ComponentModel.Win32Exception(code, what + ": " + new System.ComponentModel.Win32Exception(code).Message); }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Callback(IntPtr record);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "StartTraceW")] static extern int StartTrace(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "ControlTraceW")] static extern int ControlTrace(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong handle, ref Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", SetLastError = true, EntryPoint = "OpenTraceW")] static extern ulong OpenTrace(IntPtr logfile);
        [DllImport("advapi32.dll")] static extern int ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern int CloseTrace(ulong handle);
    }
}
