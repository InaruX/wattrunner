using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Wattrunner
{
    /// <summary>
    /// Une las piezas: el motor de lectura, el servidor del fondo, la ventana y el icono de la bandeja.
    /// El motor es uno solo, aunque lo miren a la vez la ventana y el fondo de cada monitor.
    /// </summary>
    internal sealed class Host : ApplicationContext
    {
        public readonly Monitor Monitor;
        public readonly HomeAssistant Home;
        public readonly ServerWatch Server;
        public readonly NetWatch Net;
        public readonly Launcher Launch;
        public readonly GameNews News;
        RestWatch rest;
        public readonly GameLog Games;
        public readonly MediaWatch Media;
        public readonly CinemaWatch Cinema;
        readonly PadWatch pads;
        readonly System.Collections.Generic.Dictionary<string, ChatDock> chats = new System.Collections.Generic.Dictionary<string, ChatDock>();
        readonly AwayWatch awayWatch;
        readonly EcoMode eco; readonly GearWatch gear;
        readonly HaReporter reporter;
        readonly WheelWatch wheel;
        public Config Cfg { get; private set; }
        public bool AutoStart { get; private set; }

        readonly Control ui = new Control();
        readonly WallpaperServer server;
        readonly NotifyIcon tray;
        readonly System.Windows.Forms.Timer trayTimer;
        readonly RegisteredWaitHandle showWait, quitWait;
        readonly bool background; readonly string[] args;
        MainForm form, settings;
        bool told, exiting;

        public Host(Config cfg, bool background, EventWaitHandle showSignal, EventWaitHandle quitSignal, string[] args)
        {
            L.Set(cfg); Cfg = cfg; this.background = background; this.args = args;
            ui.CreateControl(); IntPtr force = ui.Handle;
            Monitor = new Monitor(cfg);
            Monitor.Prices = new PriceWatch(Monitor, cfg); weather = new WeatherWatch(Monitor, cfg); netAlert = new NetAlert(Monitor, cfg);
            Monitor.Start();
            Home = new HomeAssistant(Monitor, cfg);
            Server = new ServerWatch(Monitor, cfg);
            Net = new NetWatch(Monitor, cfg);
            reporter = new HaReporter(Monitor, cfg);
            Launch = new Launcher(Monitor, cfg);
            Games = new GameLog(Monitor, Launch, cfg);
            News = new GameNews(Monitor, cfg);
            Media = new MediaWatch(Monitor);
            Cinema = new CinemaWatch(Monitor, cfg);
            pads = new PadWatch(Monitor); gear = new GearWatch(Monitor, () => Cfg);
            Home.KeyChanged += TellReady; Server.KeyChanged += TellReady; Net.KeyChanged += TellReady; Cinema.KeyChanged += TellReady; TellReady();

            if (!Program.Testing)
            {
                wheel = new WheelWatch(Monitor);
                server = new WallpaperServer(Monitor, cfg.port, OnWallpaperCommand);
                server.Start();
                foreach (var s in ChatSite.All) chats[s.Key] = new ChatDock(s, Monitor, () => server.Viewers);
                awayWatch = new AwayWatch(() => Cfg.coverMin, () => { foreach (var s in ChatSite.All) if (s.Private) chats[s.Key].Command("tapar"); });      // YouTube no: viéndolo es normal no tocar nada
                rest = new RestWatch(() => Cfg.restMin, () => awayWatch.Seconds, on => Monitor.Keep("rest", new { type = "rest", on }));
                eco = new EcoMode(Monitor, () => Games.Playing, () => Cfg, () => awayWatch.Seconds); Monitor.Mode = () => eco.Mode;
                Microsoft.Win32.SystemEvents.SessionEnded += OnSessionEnded;
                showWait = ThreadPool.RegisterWaitForSingleObject(showSignal, (s, t) => OnUi(() => ShowWindow()), null, -1, false);
                quitWait = ThreadPool.RegisterWaitForSingleObject(quitSignal, (s, t) => OnUi(ExitThread), null, -1, true);

                var menu = new ContextMenuStrip();
                menu.Items.Add("Abrir Wattrunner", null, (o, e) => ShowWindow()).Font = new Font(menu.Font, FontStyle.Bold);
                menu.Items.Add("Ajustes", null, (o, e) => ShowSettings(null));
                menu.Items.Add("-");
                menu.Items.Add("Salir", null, (o, e) => ExitThread());
                menu.Opening += (o, e) => { menu.Items[0].Text = L.T("Abrir Wattrunner"); menu.Items[1].Text = L.T("Ajustes"); menu.Items[3].Text = L.T("Salir"); };      // puede haber cambiado el idioma
                tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath), Text = "Wattrunner", ContextMenuStrip = menu, Visible = true };
                tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };
                trayTimer = new System.Windows.Forms.Timer { Interval = 4000 };
                trayTimer.Tick += (o, e) => { double w = Monitor.LastWall; if (w > 0) tray.Text = "Wattrunner: " + w.ToString("0") + " W"; };
                trayTimer.Start();
                ThreadPool.QueueUserWorkItem(_ => { bool on = Autostart.Enabled(); OnUi(() => { AutoStart = on; if (form != null) form.SendAutoStart(null); }); });
            }
            if (!background) ShowWindow();
        }

        void OnUi(Action a)
        {
            try { if (!ui.IsDisposed) ui.BeginInvoke(a); }
            catch (InvalidOperationException) { /* la app se está cerrando */ }
        }

        public void OnWallpaperCommand(string what, string v)
        {
            if (what == "casa") { Home.Watch(v); return; }
            if (what == "servidor") { Server.Watch(v); return; }
            if (what == "red") { Net.Watch(v); return; }
            if (what == "rueda") { OnUi(() => { if (!exiting) wheel.Watch(v == "1"); }); return; }
            if (what == "juegos") { ThreadPool.QueueUserWorkItem(_ => { try { Games.Send(); News.Want(Games.Ids()); } catch (Exception ex) { Log.Write("Diario de juego", ex); } }); return; }
            if (what == "chat") { ChatDock d; int cut = (v ?? "").IndexOf('-'); if (cut > 0 && ChatOn(Cfg, v.Substring(0, cut)) && chats.TryGetValue(v.Substring(0, cut), out d)) { string c = v.Substring(cut + 1); if (d == chats["gu"] && (c.StartsWith("ir-") || c.StartsWith("buscar-"))) d.Go(GameGuide.Url(Games.NameOf(c.Substring(c.IndexOf('-') + 1)), c[0] == 'b', Cfg.guides)); else d.Command(c); } return; }      // «wa-quitar», «tg-poner-…»
            if (what == "ahorro") { if (eco != null) ThreadPool.QueueUserWorkItem(_ => eco.Set(v)); return; }
            if (what == "fallo") { PageFault(v); return; }
            if (what == "consumo") { ThreadPool.QueueUserWorkItem(_ => { try { Monitor.SendDays(); } catch (Exception ex) { Log.Write("Calendario de consumo", ex); } }); return; }
            if (what == "panel") { OnUi(() => SetLayout(v)); return; }
            if (what == "equipo") { if (!Cfg.powerButtons) return; ThreadPool.QueueUserWorkItem(_ => PowerOff.Do(Monitor, v)); return; }
            if (what == "cine") { Cinema.Command(v); return; }
            if (what == "musica") { Media.Command(v); return; }
            if (what == "volumen") { Media.Volume(v); return; }
            if (what == "abrir") { Launch.Open(v); return; }
            if (what == "noticia") { News.Open(v); return; }
            if (what == "web") { Server.OpenWeb(v); return; }
            if (what == "luz") { Home.Light(v); return; }
            OnUi(() => { if (what == "elevate" && !Program.IsAdmin) Elevate(true); else ShowSettings(v); });
        }

        int faults;
        /// <summary>Un fallo en la ventana o en el fondo. Como lo escribe la página, se limita lo que ocupa y cuántos se apuntan.</summary>
        void PageFault(string v)
        {
            if (string.IsNullOrWhiteSpace(v) || Interlocked.Increment(ref faults) > 40) return;
            v = new string(v.Take(1000).Where(c => c == '\n' || !char.IsControl(c)).ToArray());
            Log.Write("Error en la pantalla", new InvalidOperationException(v));
        }

        public void ShowWindow()
        {
            if (form == null)
            {
                form = new MainForm(this, args);
                form.FormClosed += (o, e) => { form = null; OnWindowClosed(); };
                form.Show();
            }
            ToFront(form);
        }

        /// <summary>Los ajustes en su propia ventana, sin abrir el panel: es lo que pide el fondo.</summary>
        public void ShowSettings(string page)
        {
            if (settings == null)
            {
                settings = new MainForm(this, args, true) { SettingsPage = page };
                settings.FormClosed += (o, e) => settings = null;
                settings.Show();
            }
            else { settings.SettingsPage = page; settings.ShowSettings(); }
            ToFront(settings);
        }

        /// <summary>Un instante encima de todo: si no, Windows puede dejarla detrás cuando la pide el fondo.</summary>
        void ToFront(MainForm f)
        {
            if (f.WindowState == FormWindowState.Minimized) Native.ShowWindow(f.Handle, 9);
            f.TopMost = true; f.Activate(); Native.SetForegroundWindow(f.Handle);
            f.TopMost = Cfg.topMost;
        }

        void OnWindowClosed()
        {
            if (exiting) return;
            if (server == null || !(background || server.EverConnected)) { ExitThread(); return; }
            if (told) return;
            told = true;
            tray.ShowBalloonTip(5000, L.T("Wattrunner sigue en segundo plano"), L.T("Así el fondo de pantalla recibe datos. Para cerrarlo del todo, clic derecho en este icono y Salir."), ToolTipIcon.None);
        }

        /// <summary>Qué hay configurado. Casa, Cine y Servidor no salen hasta entonces.</summary>
        object Ready(Config c)
        {
            return new { casa = c.haUrl != "" && Home.HasKey, jelly = c.jellyfinUrl != "" && Cinema.HasKey, servidor = c.pulseUrl != "" && Server.HasKey, dns = c.adguardUrl != "" && Net.HasKey };
        }
        void TellReady() { Monitor.SetReady(Ready(Cfg)); }

        readonly WeatherWatch weather; readonly NetAlert netAlert;
        static bool ChatOn(Config c, string key) { return key == "gu" ? c.guide && c.Tab("juegos") : key == "yt" ? c.chats.Contains("yt") && c.Tab("cine") : c.chats.Contains(key); }
        public void SetConfig(Config c)
        {
            foreach (var d in chats) if (ChatOn(Cfg, d.Key) && !ChatOn(c, d.Key)) d.Value.Command("cerrar");
            L.Set(c); Cfg = c; string error = c.Save(); var seen = settings ?? form; if (error != null && seen != null) seen.SaveFailed(error);
            Monitor.Ready = Ready(c); Monitor.SetConfig(c); Games.SetConfig(c); netAlert.SetConfig(c); Monitor.Prices.SetConfig(c); weather.SetConfig(c); Home.SetConfig(c); Server.SetConfig(c); Net.SetConfig(c); Launch.SetConfig(c); News.SetConfig(c); Cinema.SetConfig(c); reporter.SetConfig(c);
        }

        /// <summary>El usuario ha movido las cajas de la pestaña PC, en la ventana o en el fondo.</summary>
        void SetLayout(string v)
        {
            string s = Panels.Clean(v); if (s == Cfg.layout || (s == "" && !string.IsNullOrEmpty(v))) return;
            var js = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }; var c = js.Deserialize<Config>(js.Serialize(Cfg)); c.layout = s; SetConfig(c.Clean());
        }

        public string SetAutoStart(bool on) { string error = Autostart.Set(on); if (error == null) AutoStart = on; return error; }


        public void Elevate(bool hidden) { if (Program.Elevate(hidden)) ExitThread(); }

        /// <summary>Al apagar el PC o cerrar la sesión, Windows no espera: hay que dejarlo todo como estaba y guardar aquí mismo.</summary>
        void OnSessionEnded(object s, Microsoft.Win32.SessionEndedEventArgs e) { Autostart.End(); if (ui.InvokeRequired) ui.Invoke(new Action(ExitThread)); else ExitThread(); }

        protected override void ExitThreadCore()
        {
            if (exiting) return;
            exiting = true;
            if (!Program.Testing) Microsoft.Win32.SystemEvents.SessionEnded -= OnSessionEnded;
            if (trayTimer != null) trayTimer.Stop();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            if (showWait != null) showWait.Unregister(null);
            if (quitWait != null) quitWait.Unregister(null);
            if (rest != null) rest.Dispose();
            if (awayWatch != null) awayWatch.Dispose();
            if (eco != null) eco.Dispose();
            foreach (var d in chats.Values) d.Dispose();
            if (server != null) server.Dispose();
            if (settings != null) settings.Close();
            if (form != null) { var f = form; form = null; f.Close(); }
            if (wheel != null) wheel.Dispose();
            reporter.Dispose(); Home.Dispose(); Server.Dispose(); Net.Dispose(); Launch.Dispose(); News.Dispose(); Media.Dispose(); Cinema.Dispose(); pads.Dispose(); gear.Dispose();
            netAlert.Dispose(); weather.Dispose(); Monitor.Prices.Dispose(); Monitor.Dispose();
            Games.Dispose();
            base.ExitThreadCore();
        }
    }
}
