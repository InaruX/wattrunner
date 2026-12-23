using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace Wattrunner
{
    /// <summary>
    /// Opciones:  --fondo  arranca oculto, en la bandeja       --sin-admin  no pide permisos
    ///            --salir  cierra la copia abierta
    ///            --instalar-fondo [carpeta]  copia el fondo a Wallpaper Engine
    ///            --arranque si|no  activa o quita el arranque con Windows (necesita permisos)
    /// </summary>
    internal static class Program
    {
        public static readonly bool IsAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        /// <summary>Captura de revisión: no guarda nada y puede convivir con la app abierta.</summary>
        public static bool Testing;
        static string MutexName = Product.Id + ".Instancia", ShowName = Product.Id + ".Mostrar", QuitName = Product.Id + ".Salir";
        static Mutex single;
        internal static string Suffix = "";

        [STAThread]
        static int Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { if (e.ExceptionObject is Exception x) Log.Write("Error no controlado", x); };
            Application.ThreadException += (s, e) => Log.Write("Error en la ventana", e.Exception);

            int a = Array.IndexOf(args, "--arranque");
            if (a >= 0) { L.Set(Config.Load()); return Autostart.Set(a + 1 < args.Length && args[a + 1] == "si") == null ? 0 : 1; }

            int f = Array.IndexOf(args, "--instalar-fondo");
            if (f >= 0) { var c = Config.Load(); L.Set(c); string bad = WallpaperInstall.Run(c, f + 1 < args.Length ? args[f + 1] : null); if (bad != null) Log.Write("Instalar el fondo", new InvalidOperationException(bad)); return bad == null ? 0 : 1; }

            int g = Array.IndexOf(args, FanGuard.Arg), watched;
            if (g >= 0) return g + 1 < args.Length && int.TryParse(args[g + 1], out watched) ? FanGuard.Run(watched) : 1;

            // Solo para pruebas: permite abrir una segunda copia con otro nombre.
            int n = Array.IndexOf(args, "--instancia");
            if (n >= 0 && n + 1 < args.Length) { MutexName += "." + args[n + 1]; ShowName += "." + args[n + 1]; QuitName += "." + args[n + 1]; }
            if (n >= 0 && n + 1 < args.Length) Suffix = "." + args[n + 1];
            int w = Array.IndexOf(args, "--chat"), owner;      // ventana de WhatsApp o Telegram: la abre el motor, sin permisos
            if (w >= 0) { L.Set(Config.Load()); var site = w + 2 < args.Length ? ChatSite.Of(args[w + 1]) : null; return site != null && int.TryParse(args[w + 2], out owner) ? ChatWindow.Run(site, owner) : 1; }
            if (args.Contains("--salir")) { Signal(QuitName); return 0; }

            var cfg = Config.Load(); L.Set(cfg);
            Testing = args.Contains("--captura");
            bool hidden = args.Contains("--fondo") && !Testing;

            // Si ya está abierta, se le pide que se muestre. Va antes que los permisos para no pedirlos en balde.
            if (!Testing && !args.Contains("--elevado") && AlreadyRunning()) { if (!hidden) AskToShow(); return 0; }
            // Las temperaturas de los discos, los FPS y lo que da Armoury Crate exigen permisos de administrador. Si se dice que no, la app sigue con lo demás.
            if (!Testing && !IsAdmin && cfg.askAdmin && !args.Contains("--sin-admin") && Elevate(hidden)) return 0;

            // La misma cuenta debe poder abrirlos con y sin permisos de administrador.
            var me = WindowsIdentity.GetCurrent().User; bool isNew;
            var ms = new MutexSecurity(); ms.AddAccessRule(new MutexAccessRule(me, MutexRights.FullControl, AccessControlType.Allow));
            var es = new EventWaitHandleSecurity(); es.AddAccessRule(new EventWaitHandleAccessRule(me, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            EventWaitHandle show = null, quit = null;
            if (!Testing)
            {
                single = new Mutex(false, MutexName, out isNew, ms);
                bool mine;
                try { mine = single.WaitOne(args.Contains("--elevado") ? 8000 : 0); }
                catch (AbandonedMutexException) { mine = true; }
                if (!mine) { if (!hidden) AskToShow(); return 0; }
                if (hidden && !Autostart.Begin()) { single.ReleaseMutex(); return 1; }
                show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName, out isNew, es);
                quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitName, out isNew, es);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var host = new Host(cfg, hidden, show, quit, args)) Application.Run(host);
            if (!Testing) Autostart.End();
            if (single != null) single.ReleaseMutex();
            return 0;
        }

        static bool AlreadyRunning()
        {
            Mutex m;
            try { if (!Mutex.TryOpenExisting(MutexName, MutexRights.Synchronize, out m)) return false; m.Dispose(); return true; }
            catch (UnauthorizedAccessException) { return true; }
        }

        static void AskToShow() { Native.AllowSetForegroundWindow(-1); Signal(ShowName); }

        static void Signal(string name)
        {
            EventWaitHandle e;
            try { if (EventWaitHandle.TryOpenExisting(name, EventWaitHandleRights.Modify, out e)) using (e) e.Set(); }
            catch (UnauthorizedAccessException ex) { Log.Write("No se pudo avisar a la copia abierta", ex); }
        }

        /// <summary>Reabre la app como administrador. Devuelve false si el usuario cancela el aviso de Windows.</summary>
        public static bool Elevate(bool hidden)
        {
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--elevado" + (hidden ? " --fondo" : "")) { UseShellExecute = true, Verb = "runas", WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory });
                return true;
            }
            catch (Win32Exception) { return false; }
        }
    }
}
