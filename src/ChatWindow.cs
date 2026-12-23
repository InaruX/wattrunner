using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Wattrunner
{
    /// <summary>
    /// La web oficial de WhatsApp, Telegram, Claude o YouTube en una ventana sin bordes, encajada en el hueco del fondo. Cada una corre en su
    /// proceso (--chat wa|tg|cl|yt|gu) y sin permisos de administrador. No lee mensajes: en WhatsApp recoloca la página cuando es estrecha
    /// (ui\whatsapp-vista.js; Telegram ya trae su vista de móvil), y del título saca cuántos chats hay sin leer.
    /// </summary>
    internal sealed class ChatSite
    {
        public string Key, Name, Home, Host, Folder; public bool Counts, Video, Private, Any; public double Zoom = .8;
        public static readonly ChatSite[] All =
        {
            new ChatSite { Key = "wa", Name = "WhatsApp", Home = "https://web.whatsapp.com/", Host = "web.whatsapp.com", Folder = "whatsapp", Counts = true, Private = true },
            new ChatSite { Key = "tg", Name = "Telegram", Home = "https://web.telegram.org/a/", Host = "web.telegram.org", Folder = "telegram", Counts = true, Private = true },
            new ChatSite { Key = "cl", Name = "Claude", Home = "https://claude.ai/new", Host = "claude.ai", Folder = "claude", Private = true },
            new ChatSite { Key = "yt", Name = "YouTube", Home = "https://www.youtube.com/", Host = "youtube.com", Folder = "youtube", Video = true, Zoom = 1 },
            new ChatSite { Key = "gu", Name = "Guía", Folder = "guia", Any = true, Zoom = 1 },      // la página la dice el motor; dentro se puede ir a cualquier web
        };
        public string MapName { get { return "Local\\" + Product.Id + ".Chat." + Key + Program.Suffix; } }
        public static ChatSite Of(string key) { return Array.Find(All, s => s.Key == key); }
    }

    internal sealed class ChatWindow : Form
    {
        internal const int Message = 0x8000 + 71, DockIt = 1, HideIt = 2, Big = 3, StopIt = 4, CoverIt = 5, GoTo = 6, Back = 7, UrlAt = 64, UrlMax = 1000, Size_ = UrlAt + 4 + UrlMax * 2;
        static readonly Color Ink = Color.FromArgb(12, 9, 18);

        enum Mode { Hidden, Docked, Big }
        readonly ChatSite site; readonly int owner; readonly MemoryMappedFile map; readonly MemoryMappedViewAccessor mem;
        readonly Timer watch = new Timer { Interval = 300 };
        WebView view; Mode mode = Mode.Hidden; string address; bool wantDock, raised, wasActive; Rectangle dock; DateTime shrunk, grown; int beat;

        /// <summary>Se queda abierta hasta que el motor (owner) se cierre.</summary>
        public static int Run(ChatSite site, int owner)
        {
            bool made; var map = MemoryMappedFile.CreateOrOpen(site.MapName, Size_);
            using (var mem = map.CreateViewAccessor())
            using (var one = new System.Threading.Mutex(true, site.MapName + ".uno", out made))
            {
                if (!made) return 0;
                Application.EnableVisualStyles();
                using (var w = new ChatWindow(site, owner, map, mem)) { IntPtr h = w.Handle; mem.Write(0, h.ToInt64()); Application.Run(); }
                mem.Write(0, 0L);
            }
            return 0;
        }

        ChatWindow(ChatSite site, int owner, MemoryMappedFile map, MemoryMappedViewAccessor mem)
        {
            this.site = site; this.owner = owner; this.map = map; this.mem = mem;
            Text = L.T(site.Name) + " (Wattrunner)"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; BackColor = Ink;
            AutoScaleMode = AutoScaleMode.None; Bounds = new Rectangle(0, 0, 520, 600);
            watch.Tick += (o, e) => Beat(); watch.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle = (c.ExStyle | 0x80) & ~0x40000; return c; } }     // ni en Alt+Tab ni en la barra de tareas
        protected override void OnFormClosed(FormClosedEventArgs e) { base.OnFormClosed(e); watch.Stop(); var c = view; view = null; if (c != null) c.Close(); Application.ExitThread(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (!opening) { opening = true; Open(); } }
        bool opening;

        async void Open()
        {
            try
            {
                string data = Path.Combine(Config.DataDir, site.Folder); Directory.CreateDirectory(data);
                var web = await WebView.Open(Handle, data, null, () => IsDisposed); if (web == null) return;
                view = web; web.Back = Ink; web.Bounds = ClientRectangle; web.Visible = mode != Mode.Hidden;
                web.Dark();
                web.Zoom = LoadZoom();
                web.Zoomed = z => { if (mode == Mode.Docked) SaveZoom(z); };
                // Aquí solo se queda la web del chat; los enlaces de los chats van al navegador de siempre
                web.Going = (to, user) =>
                {
                    if (site.Any && to.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) { web.Go("https://" + to.Substring(7)); return true; }
                    if (!Ours(to) && !SignIn(to)) { if (user) Browser(to); return true; }
                    if (site.Key == "wa") web.Muted = true;      // cada página empieza muda
                    return false;
                };
                web.NewWindow = (to, user) => { if (SignIn(to) && site.Key == "cl") return false; if (user) { if (site.Any && Ours(to)) web.Go(to); else Browser(to); } return true; };
                if (site.Any) web.Download = () => true;      // es para leer: nada de descargas
                // Micrófono, cámara y portapapeles se preguntan; lo demás (avisos, ubicación) no
                web.Asking = (from, what) => site.Any || !Ours(from) || !(what == WebAsk.Microphone || what == WebAsk.Camera || what == WebAsk.ClipboardRead);
                if (site.Counts) web.Title = title => { var m = Regex.Match(title, @"^\(?(\d{1,4})\)?\s"); mem.Write(8, m.Success ? int.Parse(m.Groups[1].Value) : 0); };
                web.Failed = what => { if (what == WebFail.Browser) BeginInvoke(new Action(Close)); else if (what == WebFail.Page) web.Reload(); };
                // Con poco ancho, la lista o la conversación, no las dos. Si WhatsApp cambia y esto falla, se ve como siempre
                if (site.Key == "wa")
                {
                    // Muda de serie: WhatsApp toca un sonido con cada mensaje aunque no tenga permiso para avisar
                    web.Muted = true;
                    web.Message = (from, json) => { if (Ours(from)) web.Muted = json != "\"sonido:1\""; };
                    await web.OnEveryPage(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui", "whatsapp-sonido.js")));
                }
                if (site.Key == "wa") await web.OnEveryPage(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui", "whatsapp-vista.js")).Replace("Volver a la lista", L.T("Volver a la lista")).Replace("#fcee0a", Config.Load().Accent));
                if (IsDisposed) return;
                if (address != null || site.Home != null) web.Go(address ?? site.Home);
            }
            catch (Exception ex) { Log.Write(site.Name + " no se ha podido abrir", ex); if (!IsDisposed) Close(); }
        }

        bool Ours(string uri) { Uri u; return Uri.TryCreate(uri, UriKind.Absolute, out u) && u.Scheme == "https" && (site.Any || u.Host == site.Host || (site.Video && u.Host.EndsWith("." + site.Host, StringComparison.Ordinal))); }
        /// <summary>Claude y YouTube pueden pedir entrar con Google o Apple: esa página tiene que abrirse aquí para que la sesión sirva.</summary>
        bool SignIn(string uri) { return !site.Counts && SignInPage(uri); }
        /// <summary>Google termina de entrar en la dirección de cada país: accounts.google.es, .co.uk, .com.mx…</summary>
        internal static bool SignInPage(string uri) { Uri u; return Uri.TryCreate(uri, UriKind.Absolute, out u) && u.Scheme == "https" && Regex.IsMatch(u.Host, @"^(accounts\.google\.(com|[a-z]{2}|com?\.[a-z]{2})|appleid\.apple\.com)$"); }
        static void Browser(string uri)
        {
            Uri u; if (!Uri.TryCreate(uri, UriKind.Absolute, out u) || (u.Scheme != "https" && u.Scheme != "http")) return;
            try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch (Exception ex) { Log.Write("Enlace de un chat", ex); }
        }

        string ZoomPath { get { return Path.Combine(Config.DataDir, site.Folder + "-zoom.txt"); } }
        double LoadZoom()
        {
            double z; try { if (File.Exists(ZoomPath) && double.TryParse(File.ReadAllText(ZoomPath), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z) && z >= .4 && z <= 2) return z; } catch (IOException) { }
            return site.Zoom;
        }
        void SaveZoom(double z) { try { File.WriteAllText(ZoomPath, z.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); } catch (IOException) { } }

        // ---- Colocación ----

        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            if (m.Msg == Message)
            {
                int what = m.WParam.ToInt32();
                if (what == DockIt) { dock = new Rectangle(mem.ReadInt32(16), mem.ReadInt32(20), mem.ReadInt32(24), mem.ReadInt32(28)); wantDock = true; if (mode != Mode.Big) Go(Mode.Docked); }
                else if (what == HideIt || what == StopIt) { if (what == StopIt && view != null && mode != Mode.Big) view.Run("document.querySelectorAll('video,audio').forEach(v=>v.pause())"); wantDock = false; if (mode != Mode.Big) Go(Mode.Hidden); }
                else if (what == CoverIt) { wantDock = false; Go(Mode.Hidden); }
                else if (what == GoTo)
                {
                    int n = mem.ReadInt32(UrlAt); var c = new char[Math.Max(0, Math.Min(UrlMax, n))]; mem.ReadArray(UrlAt + 4, c, 0, c.Length); string u = new string(c);
                    if (Ours(u)) { address = u; if (view != null) view.Go(u); }
                }
                else if (what == Back) { if (view != null && view.CanGoBack) view.GoBack(); }
                else if (what == Big && (DateTime.UtcNow - shrunk).TotalMilliseconds > 700) Go(Mode.Big);      // el mismo clic que la encoge no debe agrandarla
                return;
            }
            // Encajada va siempre detrás de las demás ventanas, también al pulsar en ella
            if (m.Msg == 0x46 && mode == Mode.Docked && !raised)
            {
                var p = (WindowPos)Marshal.PtrToStructure(m.LParam, typeof(WindowPos)); p.after = new IntPtr(1); p.flags &= ~4u;
                Marshal.StructureToPtr(p, m.LParam, false);
            }
            base.WndProc(ref m);
        }

        void Go(Mode to)
        {
            var from = mode; mode = to; mem.Write(12, to == Mode.Big ? 1 : 0);
            if (to == Mode.Hidden) { if (from == Mode.Big) Put(new IntPtr(-2), Rectangle.Empty, 3 | 0x10); Put(IntPtr.Zero, Rectangle.Empty, 0x80 | 3 | 4 | 0x10); raised = false; if (view != null) view.Visible = false; return; }
            if (to == Mode.Docked) { if (from != Mode.Docked) raised = false; Put(raised ? new IntPtr(-1) : new IntPtr(1), dock, 0x40 | 0x10); if (from == Mode.Big) { Put(new IntPtr(-2), Rectangle.Empty, 3 | 0x10); Put(new IntPtr(1), Rectangle.Empty, 3 | 0x10); } }
            else
            {
                var a = (dock.Width > 0 ? Screen.FromRectangle(dock) : Screen.PrimaryScreen).WorkingArea; int w = Math.Min(1240, a.Width * 9 / 10), h = Math.Min(900, a.Height * 9 / 10);
                wasActive = false; Put(new IntPtr(-1), new Rectangle(a.X + (a.Width - w) / 2, a.Y + (a.Height - h) / 2, w, h), 0x40);
                TakeFocus(); GetAsyncKeyState(1); grown = DateTime.UtcNow;
            }
            if (view != null) { view.Visible = true; view.Bounds = ClientRectangle; double z = to == Mode.Big ? 1 : LoadZoom(); if (Math.Abs(view.Zoom - z) > .01) view.Zoom = z; if (to == Mode.Big) view.Focus(); }
        }
        /// <summary>Al ampliar desde el fondo manda el escritorio, y Windows no deja coger el foco sin unirse a su cola.</summary>
        void TakeFocus()
        {
            int pid; int other = (int)Native.GetWindowThreadProcessId(GetForegroundWindow(), out pid), mine = GetCurrentThreadId();
            bool joined = other != 0 && other != mine && AttachThreadInput(mine, other, true);
            try { Native.SetForegroundWindow(Handle); Activate(); } finally { if (joined) AttachThreadInput(mine, other, false); }
        }
        /// <summary>Por si aun así no hubiera cogido el foco: un clic fuera también la devuelve a su hueco.</summary>
        bool ClickedOutside() { bool down = GetAsyncKeyState(1) != 0; return down && (DateTime.UtcNow - grown).TotalMilliseconds > 700 && !Bounds.Contains(Cursor.Position); }
        void Put(IntPtr after, Rectangle r, uint flags) { SetWindowPos(Handle, after, r.X, r.Y, r.Width, r.Height, flags); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (view != null) view.Bounds = ClientRectangle; }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if (view != null && mode != Mode.Hidden) view.Focus(); }

        void Beat()
        {
            if (++beat % 14 == 0) try { using (Process.GetProcessById(owner)) { } } catch (ArgumentException) { Close(); return; }      // el motor se ha cerrado
            if (mode == Mode.Hidden) return;
            IntPtr front = GetForegroundWindow();
            if (mode == Mode.Big)
            {
                // Al pulsar fuera vuelve a su hueco. Los diálogos de abrir o guardar archivos son suyos: no cuentan
                if (front == Handle || (front != IntPtr.Zero && GetAncestor(front, 3) == Handle)) wasActive = true;
                else if (front != IntPtr.Zero && (wasActive || ClickedOutside())) { shrunk = DateTime.UtcNow; Go(wantDock ? Mode.Docked : Mode.Hidden); }
                return;
            }
            // «Mostrar escritorio» sube el escritorio por encima de todo: mientras dure, esta ventana va delante de él
            if (!raised && DesktopAbove()) { raised = true; Put(new IntPtr(-1), Rectangle.Empty, 3 | 0x10); }
            else if (raised && front != Handle && front != IntPtr.Zero && !IsShell(front)) { raised = false; Put(new IntPtr(-2), Rectangle.Empty, 3 | 0x10); Put(new IntPtr(1), Rectangle.Empty, 3 | 0x10); }
        }

        static string ClassOf(IntPtr h) { var b = new StringBuilder(64); Native.GetClassNameW(h, b, b.Capacity); return b.ToString(); }
        static bool IsShell(IntPtr h) { string c = ClassOf(h); return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd"; }
        bool DesktopAbove()
        {
            IntPtr h = Handle; for (int i = 0; i < 2000; i++) { h = Native.GetWindow(h, 3); if (h == IntPtr.Zero) return false; if (Native.IsWindowVisible(h)) { string c = ClassOf(h); if (c == "Progman" || (c == "WorkerW" && FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)) return true; } }
            return false;
        }

        [StructLayout(LayoutKind.Sequential)] struct WindowPos { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(int a, int b, bool join);
        [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string title);
    }
}
