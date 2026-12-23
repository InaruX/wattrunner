using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace Wattrunner
{
    /// <summary>
    /// Arranque con Windows en segundo plano y con permisos, sin aviso cada vez.
    /// La copia que arranca vive en Archivos de programa: ahí solo escribe un administrador, así que
    /// ningún otro programa puede cambiarla para colarse con permisos al iniciar sesión.
    /// </summary>
    internal static class Autostart
    {
        const string Task = Product.Id;
        static readonly string Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Product.Id);

        /// <summary>Lo que Windows apunta si el programa se cierra de golpe: la tarea lo vuelve a abrir. Al salir a mano no se apunta nada.</summary>
        static readonly string CrashQuery = @"<QueryList><Query Id=""0"" Path=""Application""><Select Path=""Application"">*[System[Provider[@Name='Application Error'] and EventID=1000]] and *[EventData[Data='" + Product.Id + @".exe']]</Select></Query></QueryList>";

        static string MarkPath { get { return Path.Combine(Config.DataDir, "en-marcha.txt"); } }
        /// <summary>Apunta que arranca en segundo plano. Devuelve false si en 10 minutos se ha cerrado de golpe tres veces: mejor parar que abrirlo sin fin.</summary>
        public static bool Begin()
        {
            try
            {
                DateTime now = DateTime.UtcNow, t; string f = "yyyy-MM-ddTHH:mm:ss"; var ci = System.Globalization.CultureInfo.InvariantCulture;
                var last = (File.Exists(MarkPath) ? File.ReadAllLines(MarkPath) : new string[0]).Where(l => DateTime.TryParseExact(l, f, ci, System.Globalization.DateTimeStyles.None, out t) && Math.Abs((now - t).TotalMinutes) < 10).ToList();
                if (last.Count >= 3) { Log.Write(L.T("No se abre solo"), new InvalidOperationException(L.T("Wattrunner se ha cerrado de golpe varias veces seguidas. Ábrelo a mano para volver a probar."))); return false; }
                last.Add(now.ToString(f, ci)); Directory.CreateDirectory(Config.DataDir); File.WriteAllLines(MarkPath, last.ToArray());
            }
            catch (Exception ex) { Log.Write("Marca de arranque", ex); }
            return true;
        }
        public static void End() { try { File.Delete(MarkPath); } catch (Exception ex) { Log.Write("Marca de arranque", ex); } }

        static int Schtasks(string args, out string output)
        {
            var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            using (var p = Process.Start(i))
            {
                output = p.StandardError.ReadToEnd().Trim();
                p.StandardOutput.ReadToEnd();
                p.WaitForExit(15000);
                return p.ExitCode;
            }
        }

        public static bool Enabled()
        {
            string o;
            try { return Schtasks("/query /tn " + Task, out o) == 0; }
            catch (Exception ex) { Log.Write("Consulta del arranque", ex); return false; }
        }

        /// <summary>Devuelve null si todo va bien, o el motivo del fallo.</summary>
        public static string Set(bool on)
        {
            if (!Program.IsAdmin) return L.T("hace falta abrir Wattrunner con permisos de administrador");
            try
            {
                string error;
                if (!on) return Enabled() && Schtasks("/delete /f /tn " + Task, out error) != 0 ? error : null;

                string here = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                if (!string.Equals(here, Target, StringComparison.OrdinalIgnoreCase))
                {
                    CopyOwn(here, Target); CleanOld(here, Target);
                    File.WriteAllText(Path.Combine(Target, "datos.txt"), Config.DataDir);   // ambas copias comparten ajustes y kWh
                }
                string user = WindowsIdentity.GetCurrent().User.Value, xml = Path.Combine(Target, "tarea.xml");
                File.WriteAllText(xml, @"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Description>Wattrunner en segundo plano: datos para el fondo de pantalla.</Description></RegistrationInfo>
  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + user + @"</UserId></LogonTrigger>
    <EventTrigger><Enabled>true</Enabled><Subscription>" + SecurityElement.Escape(CrashQuery) + @"</Subscription><Delay>PT15S</Delay></EventTrigger></Triggers>
  <Principals><Principal id=""Author""><UserId>" + user + @"</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>5</Priority></Settings>
  <Actions Context=""Author""><Exec><Command>" + SecurityElement.Escape(Path.Combine(Target, Product.Id + ".exe")) + @"</Command><Arguments>--fondo</Arguments></Exec></Actions>
</Task>", Encoding.Unicode);
                return Schtasks("/create /f /tn " + Task + " /xml \"" + xml + "\"", out error) == 0 ? null : error;
            }
            catch (Exception ex) { Log.Write("Arranque con Windows", ex); return ex.Message; }
        }

        /// <summary>Piezas de versiones anteriores que ya no se usan: el instalador de PawnIO, hasta la 0.12, y las bibliotecas de otros, hasta la 0.15.</summary>
        static readonly string[] Gone = { "LICENCIAS-TERCEROS.md", "BlackSharp.Core.dll", "BlackSharp.Core.1.2.dll", "BlackSharp.Core.1.0.dll", "RAMSPDToolkit-NDD.dll", "DiskInfoToolkit.dll", "HidSharp.dll", "LibreHardwareMonitorLib.dll", "Microsoft.Bcl.HashCode.dll",
            "Microsoft.Web.WebView2.Core.dll", "WebView2Loader.dll", "System.Buffers.dll", "System.CodeDom.dll", "System.Memory.dll", "System.Numerics.Vectors.dll", "System.Runtime.CompilerServices.Unsafe.dll", "System.Security.AccessControl.dll",
            "System.Security.Principal.Windows.dll", "System.Threading.AccessControl.dll", @"sensores\LEEME.txt", @"sensores\PawnIO-licencia.txt", @"sensores\PawnIO.Modules-licencia.txt", @"sensores\PawnIO_setup.exe" };

        /// <summary>Quita de la copia lo que ya no tiene el original: páginas retiradas, ejecutables que el compilador apartó y piezas que ya no se usan.</summary>
        static void CleanOld(string from, string to)
        {
            foreach (string f in Gone.Select(g => Path.Combine(to, g)).Where(File.Exists)) try { File.Delete(f); } catch (Exception ex) { Log.Write("No se pudo quitar " + Path.GetFileName(f), ex); }
            string box = Path.Combine(to, "sensores"); if (Directory.Exists(box) && !Directory.EnumerateFileSystemEntries(box).Any()) try { Directory.Delete(box); } catch (Exception ex) { Log.Write("No se pudo quitar la carpeta sensores", ex); }
            foreach (string f in Directory.GetFiles(Path.Combine(to, "ui"), "*", SearchOption.AllDirectories).Concat(Directory.GetFiles(to, "*_" + Product.Id + ".exe")))
                if (!File.Exists(Path.Combine(from, f.Substring(to.Length).TrimStart('\\')))) try { File.Delete(f); } catch (Exception ex) { Log.Write("No se pudo quitar " + Path.GetFileName(f), ex); }
        }

        /// <summary>Solo lo que es del programa: quien lo abre desde Descargas tiene al lado otras cosas.</summary>
        static void CopyOwn(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string f in new[] { Product.Id + ".exe", Product.Id + ".exe.config", "speedtest.exe", "CREDITOS.md", "LICENSE" }.Where(x => File.Exists(Path.Combine(from, x)))) File.Copy(Path.Combine(from, f), Path.Combine(to, f), true);
            foreach (string d in new[] { "ui", "fondo" }) CopyDir(Path.Combine(from, d), Path.Combine(to, d));
        }

        static void CopyDir(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
        }
    }
}
