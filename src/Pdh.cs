using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Wattrunner
{
    /// <summary>
    /// Contadores de rendimiento de Windows. Se piden por su nombre en inglés,
    /// así funcionan igual con Windows en español.
    /// </summary>
    internal sealed class Pdh : IDisposable
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(string src, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(IntPtr q, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr q);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArrayW(IntPtr c, int fmt, ref int size, ref int count, IntPtr buf);
        [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr q);

        const int FMT_DOUBLE_NOCAP = 0x200 | 0x8000;
        const int MORE_DATA = unchecked((int)0x800007D2);

        IntPtr query;
        IntPtr buffer; int bufferSize;
        readonly Dictionary<string, IntPtr> counters = new Dictionary<string, IntPtr>();

        public Pdh(params string[] paths)
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
            foreach (var p in paths)
            {
                IntPtr c;
                if (PdhAddEnglishCounterW(query, p, IntPtr.Zero, out c) == 0) counters[p] = c;
            }
            PdhCollectQueryData(query);
        }

        public void Collect() { if (query != IntPtr.Zero) PdhCollectQueryData(query); }

        /// <summary>Recorre todas las instancias válidas de un contador.</summary>
        public void Each(string path, Action<string, double> visit)
        {
            IntPtr c;
            if (!counters.TryGetValue(path, out c)) return;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                int size = bufferSize, n = 0;
                int r = PdhGetFormattedCounterArrayW(c, FMT_DOUBLE_NOCAP, ref size, ref n, buffer);
                if (r == MORE_DATA)
                {
                    if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                    bufferSize = size + 8192;
                    buffer = Marshal.AllocHGlobal(bufferSize);
                    continue;
                }
                if (r != 0) return;
                for (int i = 0; i < n; i++)
                {
                    IntPtr it = buffer + i * 24;
                    int status = Marshal.ReadInt32(it, 8);
                    if (status != 0 && status != 1) continue;
                    double v = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(it, 16));
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    visit(Marshal.PtrToStringUni(Marshal.ReadIntPtr(it)), v);
                }
                return;
            }
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query);
            query = IntPtr.Zero;
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            buffer = IntPtr.Zero;
        }
    }
}
