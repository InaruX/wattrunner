using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Wattrunner
{
    /// <summary>Cuánto puede gastar cada gráfica NVIDIA. Se lo pide a su controlador (NVML), que solo acepta lo que el fabricante permite.
    /// No se guarda en la tarjeta: al reiniciar el PC vuelve solo a lo de fábrica.</summary>
    internal static class GpuLimit
    {
        /// <summary>En milivatios.</summary>
        internal sealed class Card { public string Id; public int Now, Default, Min, Max; }

        internal static Func<List<Card>> Read = ReadReal;
        internal static Func<string, int, bool> Write = WriteReal;

        static List<Card> ReadReal()
        {
            var l = new List<Card>();
            Each((h, id) =>
            {
                uint now, def, min, max;
                if (nvmlDeviceGetPowerManagementLimit(h, out now) == 0 && nvmlDeviceGetPowerManagementDefaultLimit(h, out def) == 0 && nvmlDeviceGetPowerManagementLimitConstraints(h, out min, out max) == 0 && min > 0 && max > min)
                    l.Add(new Card { Id = id, Now = (int)now, Default = (int)def, Min = (int)min, Max = (int)max });
            });
            return l;
        }

        static bool WriteReal(string id, int mw)
        {
            bool ok = false; Each((h, x) => { if (x == id) { int r = nvmlDeviceSetPowerManagementLimit(h, (uint)mw); ok = r == 0; if (!ok) Log.Write("Límite de la gráfica", new InvalidOperationException("NVML ha devuelto " + r)); } }); return ok;
        }

        static void Each(Action<IntPtr, string> what)
        {
            try
            {
                if (nvmlInit_v2() != 0) return;
                try
                {
                    uint n; if (nvmlDeviceGetCount_v2(out n) != 0) return;
                    for (uint i = 0; i < n; i++) { IntPtr h; var id = new StringBuilder(96); if (nvmlDeviceGetHandleByIndex_v2(i, out h) == 0 && nvmlDeviceGetUUID(h, id, 96) == 0) what(h, id.ToString()); }
                }
                finally { nvmlShutdown(); }
            }
            catch (DllNotFoundException) { /* no hay ninguna NVIDIA */ }
            catch (EntryPointNotFoundException) { /* su controlador es muy antiguo */ }
        }

        const string Dll = "nvml.dll";      // solo la de Windows: el programa va con permisos de administrador
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlShutdown();
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetCount_v2(out uint n);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr h);
        [DllImport(Dll, CharSet = CharSet.Ansi), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetUUID(IntPtr h, StringBuilder id, uint n);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetPowerManagementLimit(IntPtr h, out uint mw);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetPowerManagementDefaultLimit(IntPtr h, out uint mw);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetPowerManagementLimitConstraints(IntPtr h, out uint min, out uint max);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceSetPowerManagementLimit(IntPtr h, uint mw);
    }
}
