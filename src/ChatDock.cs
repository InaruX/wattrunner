using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Wattrunner
{
    /// <summary>Lado del motor: abre la ventana de una web (WhatsApp, Telegram, Claude o YouTube), le dice dónde ponerse y cuenta a las pantallas si está abierta.</summary>
    internal sealed class ChatDock : IDisposable
    {
        readonly ChatSite site; readonly Monitor monitor; readonly Func<int> viewers; readonly AutoResetEvent wake = new AutoResetEvent(false); readonly object gate = new object();
        bool want, pending, bigWanted, stop, cover, covered, back, close; string go; int orders; DateTime seen = DateTime.UtcNow; Rectangle rect; DateTime started = DateTime.MinValue; string sent = ""; volatile bool closing;

        public ChatDock(ChatSite site, Monitor monitor, Func<int> viewers)
        {
            this.site = site; this.monitor = monitor; this.viewers = viewers;
            new Thread(Loop) { IsBackground = true, Name = site.Name }.Start();
        }

        /// <summary>Lleva la ventana a una página, ahora o cuando se abra.</summary>
        public void Go(string url) { if (url.Length > ChatWindow.UrlMax) return; lock (gate) { go = url; pending = true; orders++; } wake.Set(); }

        /// <summary>«poner-x-y-ancho-alto-anchoFondo-altoFondo», «quitar», «parar» (además, pausa el vídeo), «tapar» (también si está en grande), «atras», «cerrar» o «grande».</summary>
        public void Command(string v)
        {
            lock (gate)
            {
                if (v == "tapar") { covered |= want; want = bigWanted = false; cover = true; }
                else if (v == "quitar" || v == "parar") { want = false; stop = v == "parar"; covered = false; }
                else if (v == "atras") back = true;
                else if (v == "cerrar") { want = bigWanted = false; close = true; go = null; }
                else if (v == "grande") bigWanted = true;
                else { Rectangle r; if (!Parse(v, Screen.AllScreens.Select(s => s.Bounds).ToArray(), out r) || covered) return; rect = r; want = true; close = false; }      // tapado hasta que la página se entere: si no, reaparecería sola
                pending = true; orders++;
            }
            wake.Set();
        }

        /// <summary>Pasa el hueco de la página a píxeles del monitor que tiene el tamaño del fondo.</summary>
        internal static bool Parse(string v, Rectangle[] screens, out Rectangle r)
        {
            r = Rectangle.Empty; var p = (v ?? "").Split('-'); if (p.Length != 7 || p[0] != "poner" || screens.Length == 0) return false;
            var n = new int[6]; for (int i = 0; i < 6; i++) if (!int.TryParse(p[i + 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out n[i]) || n[i] > 20000) return false;
            if (n[2] < 100 || n[3] < 100 || n[4] < 300 || n[5] < 300) return false;
            var s = screens.OrderBy(b => Math.Abs(b.Width - n[4]) + Math.Abs(b.Height - n[5])).First(); double kx = (double)s.Width / n[4], ky = (double)s.Height / n[5];
            r = Rectangle.Intersect(s, new Rectangle(s.X + (int)Math.Round(n[0] * kx), s.Y + (int)Math.Round(n[1] * ky), (int)Math.Round(n[2] * kx), (int)Math.Round(n[3] * ky)));
            return r.Width >= 100 && r.Height >= 100;
        }

        void Loop()
        {
            while (!closing)
            {
                bool waiting = false;
                try { waiting = Step(); } catch (Exception ex) { Log.Write("Ventana de " + site.Name, ex); }
                wake.WaitOne(waiting ? 250 : 1500);
            }
        }

        bool Step()
        {
            bool act, show, big, hide, tell, prev, quit; string url; int order; Rectangle r;
            lock (gate)
            {
                tell = covered; hide = cover; order = orders; prev = back; quit = close; url = go;
                if (viewers() > 0) seen = DateTime.UtcNow; else if (want && Closed()) { want = false; pending = stop = true; }      // sin fondo no hay hueco
                act = pending; show = want; big = bigWanted; r = rect;
            }
            if (tell) monitor.Emit(new { type = "chatCover" });      // el fondo puede estar en pausa: se repite hasta que contesta
            int unread; IntPtr h = Find(out unread);
            if (h == IntPtr.Zero)
            {
                Tell(false, 0);
                if (!act) return false;
                if (!show && !big) { lock (gate) if (order == orders) pending = cover = back = close = false; return false; }
                if (started != DateTime.MinValue && (DateTime.UtcNow - started).TotalSeconds > 20)
                {
                    lock (gate) pending = bigWanted = want = false;
                    started = DateTime.MinValue; monitor.Emit(new { type = "chatError", site = site.Key }); return false;
                }
                if (started == DateTime.MinValue)
                {
                    started = DateTime.UtcNow;
                    // A través del escritorio: así corre como el usuario, sin los permisos de administrador del motor
                    var t = new Thread(() => { try { Launcher.ShellOpen(Application.ExecutablePath, "--chat " + site.Key + " " + Process.GetCurrentProcess().Id); } catch (Exception ex) { Log.Write("No se pudo abrir " + site.Name, ex); } });
                    t.SetApartmentState(ApartmentState.STA); t.Start();
                }
                return true;
            }
            started = DateTime.MinValue;
            if (act)
            {
                lock (gate) if (order == orders) { pending = bigWanted = cover = close = false; } // si ha llegado otra orden, se atiende en la siguiente vuelta
                lock (gate) { if (prev) back = false; if (!quit && go == url) go = null; }      // esto se hace una vez, aunque haya que dar otra vuelta
                if (quit)
                {
                    PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
                    for (int i = 0; i < 40 && IsWindow(h) && !closing; i++) Thread.Sleep(100);      // si se reabre enseguida, que no se le hable a la que se está cerrando
                    return true;
                }
                if (url != null)
                {
                    using (var map = MemoryMappedFile.OpenExisting(site.MapName)) using (var m = map.CreateViewAccessor()) { m.Write(ChatWindow.UrlAt, url.Length); m.WriteArray(ChatWindow.UrlAt + 4, url.ToCharArray(), 0, url.Length); }
                    PostMessage(h, ChatWindow.Message, (IntPtr)ChatWindow.GoTo, IntPtr.Zero);
                }
                if (prev) PostMessage(h, ChatWindow.Message, (IntPtr)ChatWindow.Back, IntPtr.Zero);
                if (show) using (var map = MemoryMappedFile.OpenExisting(site.MapName)) using (var m = map.CreateViewAccessor()) { m.Write(16, r.X); m.Write(20, r.Y); m.Write(24, r.Width); m.Write(28, r.Height); }
                PostMessage(h, ChatWindow.Message, (IntPtr)(hide && !show ? ChatWindow.CoverIt : show ? ChatWindow.DockIt : stop ? ChatWindow.StopIt : ChatWindow.HideIt), IntPtr.Zero);
                if (big) PostMessage(h, ChatWindow.Message, (IntPtr)ChatWindow.Big, IntPtr.Zero);
            }
            Tell(true, unread);
            return false;
        }

        /// <summary>Con un juego a pantalla completa, Wallpaper Engine congela la página y deja de escuchar, pero sigue ahí:
        /// los chats y el vídeo se quedan. Solo cuenta como cerrada si ya no vive el proceso que la estaba mostrando.</summary>
        bool Closed()
        {
            if ((DateTime.UtcNow - seen).TotalSeconds < 4) return false;
            bool alive = false;
            foreach (var p in Process.GetProcesses())
                using (p) try { if (!alive && p.ProcessName.StartsWith("webwallpaper", StringComparison.OrdinalIgnoreCase) && p.StartTime.ToUniversalTime() < seen) alive = true; } catch (Exception) { /* se ha cerrado mientras tanto */ }
            return !alive;
        }

        /// <summary>La ventana de YouTube está abierta: lo usa el panel Sonido para poner nombre a lo que suena.</summary>
        public static volatile bool VideoOpen;

        void Tell(bool on, int unread)
        {
            if (site.Video) VideoOpen = on;
            string k = on + "|" + unread; if (k == sent) return; sent = k;
            monitor.Keep("chat-" + site.Key, new { type = "chatState", site = site.Key, on, unread });
        }

        IntPtr Find(out int unread)
        {
            unread = 0;
            try
            {
                using (var map = MemoryMappedFile.OpenExisting(site.MapName)) using (var m = map.CreateViewAccessor())
                { var h = new IntPtr(m.ReadInt64(0)); unread = m.ReadInt32(8); return h != IntPtr.Zero && IsWindow(h) ? h : IntPtr.Zero; }
            }
            catch (FileNotFoundException) { return IntPtr.Zero; }
        }

        /// <summary>La ventana usa la misma copia del programa: hay que esperar a que se cierre para poder actualizarla.</summary>
        public void Dispose()
        {
            closing = true; wake.Set();
            try
            {
                int n, pid; IntPtr h = Find(out n); if (h == IntPtr.Zero) return;
                Native.GetWindowThreadProcessId(h, out pid); PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
                using (var p = Process.GetProcessById(pid)) p.WaitForExit(4000);
            }
            catch (ArgumentException) { /* ya se había cerrado */ }
            catch (Exception ex) { Log.Write("Cierre de " + site.Name, ex); }
        }

        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    }
}
