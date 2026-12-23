using System;
using System.Diagnostics;
using System.IO;

namespace Wattrunner
{
    /// <summary>Apaga o reinicia el PC. Nunca fuerza el cierre: si un programa tiene algo sin guardar, Windows pregunta.</summary>
    internal static class PowerOff
    {
        /// <summary>Argumentos de shutdown.exe, o null si la orden no es una de las dos. Sin espera: con ella Windows forzaría el cierre.</summary>
        internal static string Arguments(string v) { return v == "apagar" ? "/s /t 0" : v == "reiniciar" ? "/r /t 0" : null; }

        public static void Do(Monitor monitor, string v)
        {
            string args = Arguments(v); if (args == null) return;
            if (Program.Testing) { monitor.Emit(new { type = "powerState", text = "Prueba: shutdown " + args }); return; }
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), args) { UseShellExecute = false, CreateNoWindow = true }))
                    if (p.WaitForExit(8000) && p.ExitCode != 0) throw new InvalidOperationException("shutdown.exe ha devuelto " + p.ExitCode);
            }
            catch (Exception ex)
            {
                Log.Write("Apagar o reiniciar", ex);
                monitor.Emit(new { type = "powerState", text = L.T("Windows no ha aceptado la orden. Hazlo desde el menú Inicio.") });
            }
        }
    }
}
