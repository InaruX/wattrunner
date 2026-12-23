using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Wattrunner
{
    internal sealed class MainForm : Form
    {
        const string Origin = "https://wattrunner.example/";   // dominio reservado: nunca sale a internet
        static readonly Color Ink = Color.FromArgb(7, 6, 11);

        readonly Host host;
        readonly string shotPath; readonly string[] args;
        readonly bool solo;      // solo el cuadro de Ajustes, sin el panel
        public string SettingsPage;      // en qué menú se abre
        WebView view;

        public MainForm(Host host, string[] args, bool solo = false)
        {
            this.host = host; this.args = args; this.solo = solo;
            int c = Array.IndexOf(args, "--captura");
            if (c >= 0 && c + 1 < args.Length) shotPath = args[c + 1];
            Text = solo ? L.T("Ajustes de Wattrunner") : "WATTRUNNER";
            BackColor = Ink;
            AutoScaleMode = AutoScaleMode.None;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition = FormStartPosition.CenterScreen;
            // Con la escala de la pantalla y no con CreateGraphics: ese crea ya la ventana, y Windows la centraría con el tamaño de fábrica
            float k; using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;      // la misma pantalla en la que se centra
            ClientSize = new Size(Math.Min((int)(1560 * k), wa.Width - 40), Math.Min((int)(960 * k), wa.Height - 60));
            MinimumSize = new Size((int)(760 * k), (int)(520 * k));
            if (solo) { MinimumSize = new Size((int)(640 * k), (int)(460 * k)); ClientSize = new Size(Math.Min((int)(900 * k), wa.Width - 40), Math.Min((int)(700 * k), wa.Height - 60)); }
            TopMost = host.Cfg.topMost;
            int s = Array.IndexOf(args, "--tamano");
            if (s >= 0 && s + 2 < args.Length) ClientSize = new Size(int.Parse(args[s + 1]), int.Parse(args[s + 2]));

            Shown += async (o, e) =>
            {
                try { await OpenView(); }
                catch (Exception ex)
                {
                    Log.Write("No se pudo abrir la interfaz", ex);
                    if (!Program.Testing) MessageBox.Show(this, L.T("No se pudo abrir la interfaz (WebView2).") + "\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    Close();
                }
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Frame("#07060b,#3a2e4a,#a79db8");
        }
        /// <summary>La barra de título, con los colores de la app: fondo, borde y texto.</summary>
        void Frame(string colors)
        {
            var c = (colors ?? "").Split(','); if (c.Length != 3 || !c.All(x => System.Text.RegularExpressions.Regex.IsMatch(x, "^#[0-9a-f]{6}$"))) return;
            var back = ColorTranslator.FromHtml(c[0]); int dark = back.GetBrightness() < .5 ? 1 : 0, bg = ColorTranslator.ToWin32(back), border = ColorTranslator.ToWin32(ColorTranslator.FromHtml(c[1])), text = ColorTranslator.ToWin32(ColorTranslator.FromHtml(c[2]));
            Native.DwmSetWindowAttribute(Handle, 20, ref dark, 4);      // los botones de cerrar y minimizar, claros u oscuros
            Native.DwmSetWindowAttribute(Handle, 35, ref bg, 4);
            Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
            Native.DwmSetWindowAttribute(Handle, 36, ref text, 4);
        }

        DateTime failed;
        async System.Threading.Tasks.Task OpenView()
        {
            // Carpetas separadas: WebView2 no comparte datos entre sesiones con y sin permisos.
            string data = Path.Combine(Config.DataDir, Program.IsAdmin ? "web-admin" : "web");
            Directory.CreateDirectory(data);
            var web = await WebView.Open(Handle, data, "--disable-background-networking", () => IsDisposed || Disposing); if (web == null) return;
            view = web;
            web.Back = Ink; web.Bounds = ClientRectangle; web.Menus = false;
            web.Key = k => k == 0x74 || k == 0x7B;      // ni F5 ni F12
            web.Serve("wattrunner.example", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui"));
            web.Going = (to, user) => !to.StartsWith(Origin, StringComparison.OrdinalIgnoreCase);
            web.NewWindow = (to, user) => true;
            web.Asking = (from, what) => true;
            web.Message = OnMessage;
            // Si el navegador integrado se cae, la ventana se quedaría en blanco
            web.Failed = what =>
            {
                Log.Write("El navegador integrado ha fallado", new InvalidOperationException(what.ToString()));
                if (what == WebFail.Page) { if ((DateTime.UtcNow - failed).TotalSeconds > 10) { failed = DateTime.UtcNow; web.Reload(); } else BeginInvoke(new Action(Close)); }
                else if (what == WebFail.Browser) BeginInvoke(new Action(Close));
            };
            web.Go(Origin + "index.html?lang=" + L.Lang + (solo ? "#settings" : ""));
            web.Focus();
            if (shotPath != null) TakeShot();
        }

        void OnMessage(string from, string json)
        {
            if (!from.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                var js = new JavaScriptSerializer();
                var m = js.Deserialize<Dictionary<string, object>>(json);
                switch (m["type"] as string)
                {
                    case "ready":
                        host.Monitor.Unsubscribe(Post);
                        host.Monitor.Subscribe(Post);
                        SendAutoStart(null);
                        host.Home.Status(null); host.Server.Status(null); host.Net.Status(null); host.Cinema.Status(null);
                        if (solo) ShowSettings();
                        break;
                    case "config":
                        host.SetConfig(js.ConvertToType<Config>(m["config"]).Clean());
                        TopMost = host.Cfg.topMost;
                        break;
                    case "autostart":
                        SendAutoStart(host.SetAutoStart((bool)m["value"]));
                        break;
                    case "haToken":
                        host.Home.SetToken(m["v"] as string);
                        break;
                    case "pulseToken":
                        host.Server.SetToken(m["v"] as string);
                        break;
                    case "servidor":
                        host.Server.Watch(m["v"] as string);
                        break;
                    case "adguardLogin":
                        host.Net.SetLogin(m["user"] as string, m["v"] as string);
                        break;
                    case "red":
                        host.Net.Watch(m["v"] as string);
                        break;
                    case "abrir":
                        host.Launch.Open(m["v"] as string);
                        break;
                    case "juegos":
                        host.OnWallpaperCommand("juegos", "");
                        break;
                    case "musica": case "volumen": case "cine": case "equipo": case "chat": case "ahorro": case "fallo": case "consumo": case "panel": case "noticia":
                        host.OnWallpaperCommand((string)m["type"], m["v"] as string);
                        break;
                    case "catalogo":
                        Post(host.Launch.Catalog());
                        break;
                    case "exeFind":
                        host.Launch.FindExes(Post);
                        break;
                    case "exePick":      // fuera de este aviso: el cuadro de Windows se queda esperando
                        BeginInvoke((Action)PickExe);
                        break;
                    case "web":
                        host.Server.OpenWeb(m["v"] as string);
                        break;
                    case "casaLista":
                        host.Home.List();
                        break;
                    case "fondo":
                        { string error = WallpaperInstall.Run(host.Cfg, null); if (error != null) Log.Write("Instalar el fondo", new InvalidOperationException(error)); Post(js.Serialize(new { type = "wallInstalled", error })); }
                        break;
                    case "carpeta":
                        { var t = new System.Threading.Thread(() => { try { Launcher.ShellOpen(Config.DataDir); } catch (Exception ex) { Log.Write("Carpeta de datos", ex); } }) { IsBackground = true }; t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); }
                        break;
                    case "marco":
                        Frame(m["v"] as string);
                        break;
                    case "casa":
                        host.Home.Watch(m["v"] as string);
                        break;
                    case "luz":
                        host.Home.Light(m["v"] as string);
                        break;
                    case "cerrar":      // al guardar o cancelar; fuera de este aviso, que aún usa la vista
                        if (solo) BeginInvoke((Action)(() => { leaving = true; if (!telling) Close(); }));
                        break;
                    case "fanTest":
                        host.Monitor.TestFan(m["v"] as string);
                        break;
                    case "elevate":
                        host.Elevate(false);
                        break;
                }
            }
            catch (Exception ex) { Log.Write("Mensaje de la interfaz", ex); }
        }

        bool telling, leaving;
        /// <summary>Avisa de que los ajustes no se han guardado. Fuera del aviso de la página, que se queda esperando; la ventana de Ajustes no se cierra hasta que se lee.</summary>
        public void SaveFailed(string error)
        {
            if (telling || !IsHandleCreated) return; telling = true;
            BeginInvoke((Action)(() =>
            {
                MessageBox.Show(this, L.T("No se han podido guardar los ajustes. Solo durarán hasta que cierres Wattrunner.") + "\n\n" + error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                telling = false; if (leaving) Close();
            }));
        }

        void PickExe()
        {
            using (var d = new OpenFileDialog { Title = L.T("Elige el ejecutable del juego"), Filter = L.T("Ejecutables") + " (*.exe)|*.exe", CheckFileExists = true })
                if (d.ShowDialog(this) == DialogResult.OK) Post(new JavaScriptSerializer().Serialize(new { type = "launchExe", path = d.FileName, name = ExeFinder.NameOf(d.FileName), ok = Launcher.IsExe(d.FileName) }));
        }

        public void ShowSettings() { Post(new JavaScriptSerializer().Serialize(new { type = "openSettings", v = SettingsPage })); }

        public void SendAutoStart(string error)
        {
            Post(new JavaScriptSerializer().Serialize(new { type = "autostart", on = host.AutoStart, admin = Program.IsAdmin, error }));
        }

        void Post(string json)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (view == null) return;
                    try { view.Post(json); }
                    catch (Exception ex) { Log.Write("Envío a la interfaz", ex); }
                }));
            }
            catch (InvalidOperationException) { /* la ventana se está cerrando */ }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (view == null) return;
            bool visible = WindowState != FormWindowState.Minimized;
            if (view.Visible != visible) view.Visible = visible;    // minimizada no dibuja nada
            if (visible) view.Bounds = ClientRectangle;
        }
        protected override void OnMove(EventArgs e) { base.OnMove(e); if (view != null) view.Moved(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if (view != null) view.Focus(); }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            host.Monitor.Unsubscribe(Post);
            // Primero se suelta la referencia: al cerrar, Windows aún puede mandar avisos de foco o de tamaño.
            var v = view; view = null;
            try { if (v != null) v.Close(); } catch (Exception ex) { Log.Write("Cerrar la ventana", ex); }      // con el navegador caído puede fallar
            base.OnFormClosed(e);
        }

        /// <summary>Uso interno para revisar el diseño: --captura archivo.png [--espera s] [--script js]</summary>
        async void TakeShot()
        {
            int w = Array.IndexOf(args, "--espera"), j = Array.IndexOf(args, "--script");
            try
            {
                await System.Threading.Tasks.Task.Delay(1000 * (w >= 0 ? int.Parse(args[w + 1]) : 8));
                if (view == null) return;
                if (j >= 0) { string r = await view.Run(File.ReadAllText(args[j + 1])); File.WriteAllText(shotPath + ".txt", r); await System.Threading.Tasks.Task.Delay(5000); }
                File.WriteAllBytes(shotPath, await view.Picture());
            }
            catch (Exception ex) { Log.Write("Captura", ex); }
            Close();
        }
    }
}
