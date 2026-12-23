using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Wattrunner
{
    /// <summary>Ajustes del usuario. Se guardan en config.json, en la carpeta de datos. Los valores de fábrica no llevan nada de nadie:
    /// lo que necesita un servidor o una cuenta empieza apagado.</summary>
    public sealed class Config
    {
        public sealed class Lamp { public string id { get; set; } public string name { get; set; } public double x { get; set; } = 50; public double y { get; set; } = 50; public string icon { get; set; } public string img { get; set; } }
        public sealed class Item { public string id { get; set; } public string name { get; set; } }
        public sealed class Service { public string id { get; set; } public string name { get; set; } public string url { get; set; } }

        /// <summary>Un tramo de la tarifa: qué días, de qué hora a qué hora y de qué mes a qué mes.</summary>
        public sealed class Period { public string name { get; set; } public string days { get; set; } public string from { get; set; } public string to { get; set; } public int m1 { get; set; } = 1; public int m2 { get; set; } = 12; public double price { get; set; } }

        public string lang { get; set; } = "auto";      // o «es» o «en»
        // Qué se ve
        public List<string> tabs { get; set; }      // pestañas permitidas además de PC; sin decir nada, todas. Las que necesitan algo no salen hasta que está puesto (Host.Ready)
        public List<string> chats { get; set; } = new List<string>();      // wa, tg, cl, yt
        public bool guide { get; set; } = true;
        public bool media { get; set; } = true;
        public bool powerButtons { get; set; } = true;
        public bool alerts { get; set; } = true;
        // Consumo
        public int psuWatts { get; set; } = 650;
        public string psuTier { get; set; } = "bronze";
        public double boardWatts { get; set; } = 20;      // placa y USB, fijo
        public double cpuMax { get; set; } = 125;      // solo si el procesador no dice lo que gasta
        public bool includeMonitors { get; set; } = false;
        public double monitorWatts { get; set; } = 0;      // 0 = usar el valor aproximado
        public int extraFans { get; set; } = 0;
        // Sensores
        public string gpu { get; set; } = "";      // la principal; vacío = la más potente que se vea
        public string gpuShow { get; set; } = "auto";      // cuáles se ven: «auto», «todas» o «una»
        public string hubs { get; set; } = "auto";      // concentradores de iCUE y L-Connect: «auto», «siempre» o «no»
        public bool programs { get; set; } = true;      // pedir también sus datos a iCUE, L-Connect, Armoury Crate, HWiNFO y AIDA64
        public bool ramTemp { get; set; } = true;      // leer la temperatura de los módulos de memoria
        public string boardSensor { get; set; } = "";      // vacío = la que dé un programa; «no» = ninguna
        public string pumpFan { get; set; } = "";      // vacío = la que se llame bomba; «no» = ninguna
        public Dictionary<string, string> fanNames { get; set; } = new Dictionary<string, string>();
        public double cpuWarn { get; set; } = 85;
        public double cpuCrit { get; set; } = 95;
        public double gpuWarn { get; set; } = 80;
        public double gpuCrit { get; set; } = 88;
        public double ssdWarn { get; set; } = 70;
        public double ssdCrit { get; set; } = 80;
        public double boardWarn { get; set; } = 60;
        public double boardCrit { get; set; } = 75;
        public double ramWarn { get; set; } = 70;
        public double ramCrit { get; set; } = 85;
        public double liquidWarn { get; set; } = 50;
        public double liquidCrit { get; set; } = 60;
        public double psuWarn { get; set; } = 65;
        public double psuCrit { get; set; } = 80;
        // Luz
        public double price { get; set; } = 0.15;      // el fijo, y el de reserva si falta el de por horas
        public string priceMode { get; set; } = "fijo";      // «tramos», por horas a mano; «pvpc», la regulada de España; «mercado», la del mercado europeo
        public double vat { get; set; } = 21;      // IVA de la luz, para la regulada
        public double tax { get; set; } = 0;      // impuestos que sumar en las demás
        public List<Period> periods { get; set; } = new List<Period>();
        public string holidays { get; set; } = "";      // cuentan como domingo: «12-25, 2027-03-26»
        public string zone { get; set; } = "DE-LU";      // zona del mercado
        public double extra { get; set; } = 0;      // lo que se suma a cada kWh del mercado: peajes y margen
        public double fx { get; set; } = 1;      // cuánto vale un euro en la moneda elegida
        public string currency { get; set; } = LocalMoney();
        // Ahorro
        public int ecoMin { get; set; } = -1;      // minutos sin usar el PC para poner el modo ahorro; -1 = nunca
        public bool ecoTurbo { get; set; } = true;      // quitar el turbo
        public int ecoP { get; set; } = 2500;      // tope en MHz de los núcleos rápidos; 0 = sin tope
        public int ecoE { get; set; } = 2000;      // y de los eficientes
        public int ecoHz { get; set; } = 60;      // 0 = no tocar las pantallas
        public int quietGpu { get; set; } = 70;      // tope de la gráfica en Silencio, en % de lo suyo; 100 = no tocarla
        public bool quietGame { get; set; } = true;      // en Silencio, al abrir un juego dejar puesto ese tope
        public int maxGpu { get; set; } = 100;      // lo mismo en Máximo; el fabricante pone el techo
        public bool quietFans { get; set; } = true;      // en Silencio, los de la placa con la curva «Silenciosa»
        public bool maxFans { get; set; } = true;      // en Máximo, los de la placa y la gráfica con «Fresca»
        public string fanCurves { get; set; } = "";      // «asus-06040013:30/25,50/40;…»: temperatura y velocidad; el que no está sigue como estaba
        // Ventiladores y aparatos sin cable
        public bool gear { get; set; } = true;      // batería de ratón, teclado y cascos
        // Aspecto y arranque
        public int rain { get; set; } = 2;
        public string theme { get; set; } = "cyber";      // los temas están en ui/temas.js; «propio», con los dos colores de abajo
        public string themeMain { get; set; } = "#fcee0a";
        public string themeSecond { get; set; } = "#f0287f";
        public string colors { get; set; } = "";      // los cambiados uno a uno, encima del tema: «volt:#fcee0a;cpu:#12a5c4»
        public string layout { get; set; } = "";      // cómo están puestas las cajas de la pestaña PC (ui/paneles.js); vacío = como vienen
        public bool topMost { get; set; } = false;
        public bool askAdmin { get; set; } = true;
        public int port { get; set; } = 47613;      // por donde el fondo recibe los datos
        public string city { get; set; } = "";
        public int coverMin { get; set; } = 10;      // minutos sin usar el PC para tapar los chats; 0 = solo al bloquear; -1 = nunca
        // Juegos
        public bool gameDiary { get; set; } = true;
        public bool gameNews { get; set; } = true;       // noticias de Steam en la ficha de cada juego
        public int restMin { get; set; } = 10;       // minutos sin usar el PC para poner el fondo en reposo; -1 = nunca
        public string gameDirs { get; set; } = "Games, Epic Games, GOG Games, XboxGames";
        public List<string> launchAdd { get; set; } = new List<string>();     // programas añadidos al lanzador
        public List<Item> exes { get; set; } = new List<Item>();      // juegos añadidos a mano: su archivo y su nombre
        public List<string> launchHide { get; set; } = new List<string>();    // juegos quitados de él
        public List<Service> guides { get; set; } = new List<Service>();      // web de la guía de cada juego
        // Casa (las claves van aparte, cifradas)
        public string haUrl { get; set; } = "";
        public bool haReport { get; set; } = false;    // enviar los datos del PC a Home Assistant
        public string deviceName { get; set; } = "PC";
        public string haTemp { get; set; } = "";
        public string planImg { get; set; } = "";
        public List<Lamp> lights { get; set; } = new List<Lamp>();
        public List<Item> cameras { get; set; } = new List<Item>();
        // Servidor
        public string pulseUrl { get; set; } = "";
        public string serverUrl { get; set; } = "";      // la web de Proxmox
        public string serverPool { get; set; } = "";      // carpeta que junta varios discos
        public List<Service> services { get; set; } = new List<Service>();
        public List<Item> mounts { get; set; } = new List<Item>();
        // Cine e Internet
        public string jellyfinUrl { get; set; } = "";
        public string adguardUrl { get; set; } = "";
        public string pingTo { get; set; } = "1.1.1.1";
        public bool speedtestOk { get; set; } = false;      // el usuario ha aceptado la licencia de Speedtest

        public static readonly string[] AllTabs = { "juegos", "cine", "casa", "servidor", "red" }, AllChats = { "wa", "tg", "cl", "yt" };
        static readonly string[] Themes = { "cyber", "hielo", "rojo", "morado", "propio" };
        static readonly string[] ColorKeys = { "ink", "solid", "line", "raise", "tx", "tx2", "tx3", "volt", "cpu", "gpu", "board", "ram", "ssd", "liquid", "loss", "mon", "warn", "crit", "rain1", "rain2", "rain3" };
        internal static string Colors(string s) { return string.Join(";", (s ?? "").ToLowerInvariant().Split(';').Select(x => x.Split(':')).Where(x => x.Length == 2 && ColorKeys.Contains(x[0]) && Regex.IsMatch(x[1], "^#[0-9a-f]{6}$")).GroupBy(x => x[0]).Select(g => g.Key + ":" + g.Last()[1])); }
        /// <summary>El color principal, para lo que se pinta fuera de la app, como la flecha de WhatsApp. Los de los temas son los de ui/temas.js.</summary>
        internal string Accent { get { var own = Regex.Match(colors ?? "", "(?:^|;)volt:(#[0-9a-f]{6})"); return own.Success ? own.Groups[1].Value : theme == "hielo" ? "#8fe6ff" : theme == "rojo" ? "#ff4a3d" : theme == "morado" ? "#c79bff" : theme == "propio" ? themeMain : "#fcee0a"; } }
        static string Color(string s, string normal) { s = (s ?? "").Trim().ToLowerInvariant(); return Regex.IsMatch(s, "^#[0-9a-f]{6}$") ? s : normal; }
        static readonly string[] Modes = { "fijo", "tramos", "pvpc", "mercado" }, Days = { "all", "work", "weekend", "sat", "sun" };
        /// <summary>La moneda del país que tiene puesto Windows.</summary>
        static string LocalMoney() { try { string s = RegionInfo.CurrentRegion.CurrencySymbol; return s.Length > 4 ? s.Substring(0, 4) : s; } catch (ArgumentException) { return "€"; } }
        /// <summary>«7:05» → «07:00». Los tramos van de media en media hora.</summary>
        static string Clock(string s) { var m = Regex.Match(s ?? "", @"^(\d{1,2}):(\d{2})"); if (!m.Success) return "00:00"; int h = int.Parse(m.Groups[1].Value) % 24; return h.ToString("00") + (int.Parse(m.Groups[2].Value) >= 30 ? ":30" : ":00"); }
        public bool Tab(string t) { return tabs.Contains(t); }
        /// <summary>Con la pestaña quitada no se conecta a nada, aunque la dirección siga guardada.</summary>
        public string UrlOf(string tab, string url) { return Tab(tab) ? url : ""; }

        /// <summary>No había ajustes guardados: es la primera vez que se abre.</summary>
        internal static bool First;

        public static string DataDir
        {
            get { return dataDir ?? (dataDir = FindDataDir()); }
        }
        static string dataDir;

        /// <summary>La carpeta de datos: la que diga datos.txt (la copia que arranca con Windows), «data» junto al programa si existe
        /// (versión portátil) y, si no, la del usuario.</summary>
        static string FindDataDir()
        {
            string here = AppDomain.CurrentDomain.BaseDirectory, link = Path.Combine(here, "datos.txt"), own = Path.Combine(here, "data");
            try { if (File.Exists(link)) { string d = File.ReadAllText(link).Trim(); if (Path.IsPathRooted(d) && Directory.Exists(d)) return d; } }
            catch (IOException) { /* se usa la carpeta propia */ }
            return Directory.Exists(own) ? own : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Product.Id);
        }
        static string FilePath { get { return Path.Combine(DataDir, "config.json"); } }

        public static Config Load()
        {
            try
            {
                var c = SafeFile.Read<Config>(FilePath); First = c == null && !File.Exists(FilePath);
                return (c ?? new Config()).Clean();
            }
            catch (Exception ex) { Log.Write("No se pudo leer config.json", ex); }
            return new Config().Clean();
        }

        /// <summary>Devuelve null si todo va bien, o el motivo del fallo.</summary>
        public string Save()
        {
            if (Program.Testing) return null;
            try
            {
                SafeFile.Write(FilePath, this); First = false; return null;
            }
            catch (Exception ex) { Log.Write("No se pudo guardar config.json", ex); return ex.Message; }
        }

        /// <summary>La dirección de un servicio, con su carpeta si está en una («https://casa/jellyfin») y sin usuario ni clave.</summary>
        /// <param name="page">La página propia del servicio: al copiar la dirección del navegador viene detrás, y no forma parte de ella.</param>
        static string CleanUrl(string s, string page = null)
        {
            Uri u; if (!Uri.TryCreate((s ?? "").Trim(), UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https")) return "";
            string to = u.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
            return (page == null ? to : Regex.Replace(to, "(?<=[^/])/(" + page + ")/?$", "")).TrimEnd('/');
        }

        /// <summary>Una web entera, con su ruta y lo que lleve detrás, pero sin usuario ni clave. Deja escapadas las comillas y los espacios.</summary>
        static string CleanWeb(string s)
        {
            Uri u; if (!Uri.TryCreate((s ?? "").Trim(), UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https")) return "";
            string to = u.GetComponents(UriComponents.SchemeAndServer | UriComponents.PathAndQuery | UriComponents.Fragment, UriFormat.UriEscaped); return to.Length <= 500 && to.IndexOf('"') < 0 ? to : "";
        }
        static string Short(string s, int max) { s = (s ?? "").Trim(); return s.Length > max ? s.Substring(0, max) : s; }
        static double Within(double v, double min, double max, double normal) { return double.IsNaN(v) ? normal : Math.Max(min, Math.Min(max, v)); }
        static bool Entity(string s, string kinds) { return Regex.IsMatch(s ?? "", "^(" + kinds + ")\\.[a-z0-9_]{1,120}$"); }
        /// <summary>Imágenes de la carpeta www de Home Assistant. Son públicas: se piden sin la clave.</summary>
        static string Local(string s) { s = (s ?? "").Trim(); return Regex.IsMatch(s, @"^/local/[\w\-./ ]{1,200}$") && !s.Contains("..") ? s : ""; }
        static List<Service> CleanWebs(List<Service> l, bool needWeb)
        {
            return (l ?? new List<Service>()).Where(s => s != null && !string.IsNullOrWhiteSpace(s.id)).Select(s => new Service { id = Short(s.id, 80), name = Short(s.name, 40), url = CleanWeb(s.url) })
                .Where(s => !needWeb || s.url != "").GroupBy(s => s.id).Select(g => g.First()).Take(200).ToList();
        }

        static List<string> CleanIds(List<string> l) { return (l ?? new List<string>()).Where(s => !string.IsNullOrEmpty(s) && s.Length <= 24).Distinct().Take(400).ToList(); }

        /// <summary>Nada fuera de rango llega al cálculo, venga del archivo o de la interfaz.</summary>
        public Config Clean()
        {
            if (lang != "es" && lang != "en") lang = "auto";
            tabs = tabs == null ? AllTabs.ToList() : AllTabs.Where(tabs.Contains).ToList();
            chats = AllChats.Where((chats ?? new List<string>()).Contains).ToList();
            psuWatts = Math.Max(30, Math.Min(2500, psuWatts));      // desde el cargador de un portátil pequeño
            if (!PowerModel.Tiers.ContainsKey(psuTier ?? "")) psuTier = "bronze";
            boardWatts = Within(boardWatts, 0, 150, 20); cpuMax = Within(cpuMax, 10, 600, 125);
            price = Within(price, 0, 1000, .15); if (!Modes.Contains(priceMode)) priceMode = "fijo"; vat = Within(vat, 0, 30, 21); tax = Within(tax, 0, 200, 0); extra = Within(extra, -1000, 1000, 0); fx = Within(fx, 0, 100000, 1); if (fx == 0) fx = 1;
            zone = Regex.IsMatch(zone ?? "", "^[A-Za-z0-9-]{2,20}$") ? zone : "DE-LU";
            holidays = string.Join(", ", (holidays ?? "").Split(',', ';', ' ').Select(x => x.Trim()).Where(x => Regex.IsMatch(x, @"^(\d{4}-)?(0[1-9]|1[0-2])-(0[1-9]|[12]\d|3[01])$")).Distinct().Take(80));
            periods = (periods ?? new List<Period>()).Where(p => p != null && Days.Contains(p.days)).Take(40).Select(p => new Period { name = Short(p.name, 30), days = p.days, from = Clock(p.from), to = Clock(p.to), m1 = p.m1 < 1 || p.m1 > 12 ? 1 : p.m1, m2 = p.m2 < 1 || p.m2 > 12 ? 12 : p.m2, price = Within(p.price, 0, 1000, 0) }).ToList();
            currency = priceMode == "pvpc" ? "€" : Short(currency, 4); if (currency == "") currency = LocalMoney();
            gpu = Short(gpu, 100); boardSensor = boardSensor == "no" ? "no" : ""; pumpFan = Short(pumpFan, 40); if (pumpFan.StartsWith("mb")) pumpFan = "";      // de cuando se leía el chip de la placa
            cpuWarn = Within(cpuWarn, 30, 120, 85); cpuCrit = Math.Max(cpuWarn, Within(cpuCrit, 30, 120, 95)); gpuWarn = Within(gpuWarn, 30, 120, 80); gpuCrit = Math.Max(gpuWarn, Within(gpuCrit, 30, 120, 88));
            ssdWarn = Within(ssdWarn, 30, 120, 70); ssdCrit = Math.Max(ssdWarn, Within(ssdCrit, 30, 120, 80)); boardWarn = Within(boardWarn, 30, 120, 60); boardCrit = Math.Max(boardWarn, Within(boardCrit, 30, 120, 75));
            ramWarn = Within(ramWarn, 30, 120, 70); ramCrit = Math.Max(ramWarn, Within(ramCrit, 30, 120, 85)); liquidWarn = Within(liquidWarn, 30, 120, 50); liquidCrit = Math.Max(liquidWarn, Within(liquidCrit, 30, 120, 60)); psuWarn = Within(psuWarn, 30, 120, 65); psuCrit = Math.Max(psuWarn, Within(psuCrit, 30, 120, 80));
            ecoP = ecoP <= 0 ? 0 : Math.Max(800, Math.Min(8000, ecoP)); ecoE = ecoE <= 0 ? 0 : Math.Max(800, Math.Min(8000, ecoE)); ecoHz = ecoHz <= 0 ? 0 : Math.Max(30, Math.Min(240, ecoHz)); quietGpu = Math.Max(40, Math.Min(100, quietGpu)); maxGpu = Math.Max(100, Math.Min(150, maxGpu)); fanCurves = FanCurve.Clean(fanCurves);
            port = port < 1024 || port > 65535 ? 47613 : port;
            gameDirs = Short(gameDirs, 300); guides = CleanWebs(guides, true);
            deviceName = Short(deviceName, 40); if (deviceName == "") deviceName = "PC";
            haTemp = Entity(haTemp, "sensor") ? haTemp : ""; planImg = Local(planImg);
            lights = (lights ?? new List<Lamp>()).Where(l => l != null && Entity(l.id, "light|switch")).GroupBy(l => l.id).Select(g => g.First()).Take(40)
                .Select(l => new Lamp { id = l.id, name = Short(l.name, 40), x = Within(l.x, 0, 100, 50), y = Within(l.y, 0, 100, 50), icon = l.icon == "strip" ? "strip" : "lamp", img = Local(l.img) }).ToList();
            cameras = (cameras ?? new List<Item>()).Where(c => c != null && Entity(c.id, "camera")).GroupBy(c => c.id).Select(g => g.First()).Take(6).Select(c => new Item { id = c.id, name = Short(c.name, 40) }).ToList();
            serverUrl = CleanWeb(serverUrl); serverPool = Short(serverPool, 200); services = CleanWebs(services, false);
            mounts = (mounts ?? new List<Item>()).Where(m => m != null && !string.IsNullOrWhiteSpace(m.id) && !string.IsNullOrWhiteSpace(m.name)).GroupBy(m => m.id.Trim()).Select(g => new Item { id = Short(g.Key, 200), name = Short(g.First().name, 40) }).Take(40).ToList();
            System.Net.IPAddress ip; pingTo = Short(pingTo, 100); if (!System.Net.IPAddress.TryParse(pingTo, out ip) && Uri.CheckHostName(pingTo) != UriHostNameType.Dns) pingTo = "1.1.1.1";
            if (double.IsNaN(monitorWatts)) monitorWatts = 0;
            monitorWatts = Math.Max(0, Math.Min(1000, monitorWatts));
            extraFans = Math.Max(0, Math.Min(20, extraFans));
            if (gpuShow != "todas" && gpuShow != "una") gpuShow = "auto"; if (hubs != "siempre" && hubs != "no") hubs = "auto";
            if (!Themes.Contains(theme)) theme = "cyber"; themeMain = Color(themeMain, "#fcee0a"); themeSecond = Color(themeSecond, "#f0287f"); colors = Colors(colors); layout = Panels.Clean(layout);
            rain = Math.Max(0, Math.Min(3, rain)); coverMin = Math.Max(-1, Math.Min(240, coverMin)); restMin = restMin < 1 ? -1 : Math.Min(240, restMin); ecoMin = ecoMin < 1 ? -1 : Math.Min(240, ecoMin);
            city = (city ?? "").Trim(); if (city.Length > 60) city = city.Substring(0, 60);
            haUrl = CleanUrl(haUrl, @"lovelace(/[^/]*)?"); pulseUrl = CleanUrl(pulseUrl); adguardUrl = CleanUrl(adguardUrl, @"login\.html"); jellyfinUrl = CleanUrl(jellyfinUrl, @"web(/index\.html)?");
            exes = (exes ?? new List<Item>()).Where(x => x != null && Launcher.IsExe(x.id)).GroupBy(x => x.id.Trim(), StringComparer.OrdinalIgnoreCase).Take(100)
                .Select(g => new Item { id = g.Key, name = string.IsNullOrWhiteSpace(g.First().name) ? ExeFinder.NameOf(g.Key) : Short(g.First().name, 40) }).ToList();
            launchAdd = CleanIds(launchAdd); launchHide = CleanIds(launchHide);
            fanNames = (fanNames ?? new Dictionary<string, string>())
                .Where(k => !string.IsNullOrWhiteSpace(k.Value)).Take(64)
                .ToDictionary(k => k.Key, k => k.Value.Trim().Length > 28 ? k.Value.Trim().Substring(0, 28) : k.Value.Trim());
            return this;
        }
    }

    /// <summary>kWh acumulados por día, medidos solo mientras la app está abierta.</summary>
    internal sealed class EnergyLog
    {
        readonly Dictionary<string, double> days = new Dictionary<string, double>();
        /// <summary>Lo que ha costado cada día y de cuántos kWh se sabía el precio al gastarlos.</summary>
        public sealed class Cost { public double eur { get; set; } public double kwh { get; set; } }
        readonly Dictionary<string, Cost> costs = new Dictionary<string, Cost>();
        static string CostPath { get { return Path.Combine(Config.DataDir, "costes.json"); } }
        readonly object gate = new object();      // se apunta desde la lectura y se pide desde la pantalla
        DateTime lastSave = DateTime.UtcNow;
        static string FilePath { get { return Path.Combine(Config.DataDir, "energia.json"); } }

        public EnergyLog()
        {
            days = SafeFile.Read<Dictionary<string, double>>(FilePath) ?? days;
            costs = SafeFile.Read<Dictionary<string, Cost>>(CostPath) ?? costs;
        }

        static string Key(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        public void Add(double watts, double seconds, double price)
        {
            if (seconds <= 0 || seconds > 10) return;   // tras una suspensión no se inventa consumo
            string k = Key(DateTime.Now);
            lock (gate)
            {
                double v; days.TryGetValue(k, out v);
                double kwh = watts * seconds / 3600000.0; days[k] = v + kwh;
                Cost c; if (!costs.TryGetValue(k, out c)) costs[k] = c = new Cost();
                c.eur += kwh * price; c.kwh += kwh;
            }
            if ((DateTime.UtcNow - lastSave).TotalSeconds > 60) Save();
        }

        public double Today { get { double v; return days.TryGetValue(Key(DateTime.Now), out v) ? v : 0; } }
        /// <param name="mean">Precio para el consumo de antes de apuntar costes.</param>
        double CostOf(string day, double kwh, double mean) { Cost c; return costs.TryGetValue(day, out c) ? c.eur + Math.Max(0, kwh - c.kwh) * mean : kwh * mean; }
        public double TodayCost(double mean) { return CostOf(Key(DateTime.Now), Today, mean); }
        public double Last30Cost(double mean) { string from = Key(DateTime.Now.AddDays(-29)); return days.Where(d => string.CompareOrdinal(d.Key, from) >= 0).Sum(d => CostOf(d.Key, d.Value, mean)); }
        /// <summary>Todos los días apuntados, para el calendario.</summary>
        public object[] Days(double mean) { lock (gate) return days.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => (object)new { d = d.Key, kwh = Math.Round(d.Value, 4), eur = Math.Round(CostOf(d.Key, d.Value, mean), 4) }).ToArray(); }
        public double Total { get { return days.Values.Sum(); } }
        public double Last30
        {
            get
            {
                string from = Key(DateTime.Now.AddDays(-29));
                return days.Where(d => string.CompareOrdinal(d.Key, from) >= 0).Sum(d => d.Value);
            }
        }

        public void Save()
        {
            lastSave = DateTime.UtcNow;
            if (Program.Testing) return;
            try { SafeFile.Write(FilePath, days); } catch (Exception ex) { Log.Write("No se pudo guardar energia.json", ex); }
            try { SafeFile.Write(CostPath, costs); } catch (Exception ex) { Log.Write("No se pudo guardar costes.json", ex); }
        }
    }

    internal static class Log
    {
        static readonly object gate = new object();
        static readonly HashSet<string> seen = new HashSet<string>();

        /// <summary>Sin la carpeta del usuario, que lleva su nombre. Las direcciones de la pantalla la escriben con barras normales.</summary>
        internal static string NoHome(string s)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\'); if (home.Length < 4) return s;
            return Regex.Replace(s, string.Join(@"[\\/]+", home.Split('\\').Select(Regex.Escape)) + @"(?!\w)", "%USERPROFILE%", RegexOptions.IgnoreCase);
        }

        /// <summary>Anota un error una sola vez por mensaje, para no llenar el disco cada segundo.</summary>
        public static void Write(string what, Exception ex)
        {
            lock (gate)
            {
                if (!seen.Add(what + ex.GetType().Name + ex.Message)) return;
                try
                {
                    Directory.CreateDirectory(Config.DataDir);
                    string path = Path.Combine(Config.DataDir, "errores.log"); var now = new FileInfo(path);
                    if (now.Exists && now.Length > 1 << 20) { File.Copy(path, Path.Combine(Config.DataDir, "errores-antes.log"), true); File.WriteAllText(path, ""); }
                    File.AppendAllText(path,
                        DateTime.Now.ToString("s") + "  " + NoHome(what + "\r\n" + ex) + "\r\n\r\n");
                }
                catch { /* sin disco donde escribir no hay nada más que hacer */ }
            }
        }
    }
}
