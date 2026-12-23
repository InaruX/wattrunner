using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace Wattrunner
{
    /// <summary>
    /// Bytes que mueve cada proceso, contados por Windows (ETW, Microsoft-Windows-Kernel-Network). Necesita permisos de
    /// administrador. Solo se leen el proceso, el tamaño y si el otro extremo está en casa: ni el contenido ni las webs.
    /// </summary>
    internal sealed class NetTrace : IDisposable
    {
        const string Name = Product.Id + "-Red";
        const int PropsSize = 120 + 512;
        static readonly Guid Provider = new Guid("7dd42a49-5329-4832-8dfd-43d979153a88");

        delegate void RecordCallback(IntPtr record);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int StartTraceW(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int ControlTraceW(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong handle, ref Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", SetLastError = true)] static extern ulong OpenTraceW(IntPtr logfile);
        [DllImport("advapi32.dll")] static extern int ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern int CloseTrace(ulong handle);

        readonly object gate = new object();
        readonly RecordCallback callback;       // vivo mientras Windows lo use
        readonly Thread thread;
        readonly ulong session, consumer;
        Dictionary<int, long[]> bytes = new Dictionary<int, long[]>();

        public NetTrace()
        {
            Stop();                             // por si quedó una sesión de un cierre brusco
            IntPtr props = Props(), log = IntPtr.Zero, name = IntPtr.Zero;
            try
            {
                int e = StartTraceW(out session, Name, props);
                if (e != 0) throw new Win32Exception(e);
                Guid g = Provider;
                e = EnableTraceEx2(session, ref g, 1, 4, 0x30, 0, 0, IntPtr.Zero);
                if (e != 0) throw new Win32Exception(e);

                callback = OnRecord;
                log = Zeroed(448); name = Marshal.StringToHGlobalUni(Name);
                Marshal.WriteIntPtr(log, 8, name);
                Marshal.WriteInt32(log, 28, 0x10000100);        // en directo, un aviso por evento
                Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(callback));
                consumer = OpenTraceW(log);
                if (consumer == ulong.MaxValue) throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            catch { Stop(); throw; }
            finally { Marshal.FreeHGlobal(props); if (log != IntPtr.Zero) Marshal.FreeHGlobal(log); if (name != IntPtr.Zero) Marshal.FreeHGlobal(name); }
            thread = new Thread(() => ProcessTrace(new[] { consumer }, 1, IntPtr.Zero, IntPtr.Zero)) { IsBackground = true, Name = "Red por programa" };
            thread.Start();
        }

        static IntPtr Zeroed(int size) { IntPtr p = Marshal.AllocHGlobal(size); for (int i = 0; i < size; i += 4) Marshal.WriteInt32(p, i, 0); return p; }

        static IntPtr Props()
        {
            IntPtr p = Zeroed(PropsSize);
            Marshal.WriteInt32(p, 0, PropsSize); Marshal.WriteInt32(p, 40, 1); Marshal.WriteInt32(p, 44, 0x20000);
            Marshal.WriteInt32(p, 48, 64); Marshal.WriteInt32(p, 52, 16); Marshal.WriteInt32(p, 56, 64);        // hasta 4 MB de memoria
            Marshal.WriteInt32(p, 64, 0x100); Marshal.WriteInt32(p, 68, 1); Marshal.WriteInt32(p, 116, 120);
            return p;
        }

        static void Stop() { IntPtr p = Props(); try { ControlTraceW(0, Name, p, 1); } finally { Marshal.FreeHGlobal(p); } }

        void OnRecord(IntPtr r)
        {
            int id = (ushort)Marshal.ReadInt16(r, 40), length = (ushort)Marshal.ReadInt16(r, 86);
            bool v4 = id == 10 || id == 11 || id == 42 || id == 43, v6 = id == 26 || id == 27 || id == 58 || id == 59;
            if (!(v4 && length >= 16) && !(v6 && length >= 40)) return;
            IntPtr d = Marshal.ReadIntPtr(r, 96);
            bool home;
            if (v4)
            {
                bool a = Private4(d, 8), b = Private4(d, 12);
                if (Marshal.ReadByte(d, 8) == 127 || Marshal.ReadByte(d, 12) == 127) return;       // dentro del propio PC
                home = a && b;
            }
            else
            {
                if (Loop6(d, 8) || Loop6(d, 24)) return;
                home = Private6(d, 8) || Private6(d, 24) || Marshal.ReadInt64(d, 8) == Marshal.ReadInt64(d, 24);
            }
            int pid = Marshal.ReadInt32(d, 0); long size = (uint)Marshal.ReadInt32(d, 4);
            int slot = (home ? 2 : 0) + (id == 10 || id == 26 || id == 42 || id == 58 ? 1 : 0);
            lock (gate)
            {
                long[] n;
                if (!bytes.TryGetValue(pid, out n)) bytes[pid] = n = new long[4];
                n[slot] += size;
            }
        }

        static bool Private4(IntPtr p, int at)
        {
            int a = Marshal.ReadByte(p, at), b = Marshal.ReadByte(p, at + 1);
            return a == 10 || a == 127 || a == 0 || a >= 224 || a == 192 && b == 168 || a == 172 && b >= 16 && b < 32 || a == 169 && b == 254;
        }
        static bool Private6(IntPtr p, int at)
        {
            int a = Marshal.ReadByte(p, at), b = Marshal.ReadByte(p, at + 1);
            return a == 0xff || (a & 0xfe) == 0xfc || a == 0xfe && (b & 0xc0) == 0x80;
        }
        static bool Loop6(IntPtr p, int at) { return Marshal.ReadInt64(p, at) == 0 && Marshal.ReadInt64(p, at + 8) == 1L << 56; }

        /// <summary>Lo contado desde la última llamada, por proceso: bajada y subida de Internet, bajada y subida en casa.</summary>
        public Dictionary<int, long[]> Take()
        {
            lock (gate) { var r = bytes; bytes = new Dictionary<int, long[]>(); return r; }
        }

        public bool Alive { get { return thread.IsAlive; } }

        public void Dispose() { Stop(); CloseTrace(consumer); thread.Join(2000); }
    }
}
