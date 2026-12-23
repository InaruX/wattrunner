using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Media.Control;
using Player = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Wattrunner
{
    /// <summary>
    /// Qué suena y a qué volumen. La canción la publica el propio navegador o reproductor en Windows (lo mismo
    /// que sale con las teclas multimedia) y los volúmenes son los del mezclador. Solo se mira con el panel a la vista.
    /// </summary>
    internal sealed class MediaWatch : IDisposable
    {
        readonly Monitor monitor;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly object gate = new object();
        readonly Queue<Action> todo = new Queue<Action>();
        DateTime until; volatile bool closing, resend;
        GlobalSystemMediaTransportControlsSessionManager manager; Player player;
        string artKey; bool mediaBroken;

        public MediaWatch(Monitor monitor)
        {
            this.monitor = monitor;
            var t = new Thread(Loop) { IsBackground = true, Name = "Sonido" };
            t.SetApartmentState(ApartmentState.MTA); t.Start();
        }

        /// <summary>«abrir» o vacío renuevan la vigilancia; «play», «next», «prev» y «seek-segundos» mandan al reproductor.</summary>
        public void Command(string v)
        {
            lock (gate)
            {
                until = DateTime.UtcNow.AddSeconds(25);
                if (v == "abrir") resend = true;
                else if (!string.IsNullOrEmpty(v)) todo.Enqueue(() => Control(v));
                else return;
            }
            wake.Set();
        }

        /// <summary>«clave-55» pone el volumen al 55 %; «clave-m» silencia o quita el silencio. La clave «master» es el general.</summary>
        public void Volume(string v)
        {
            int cut = (v ?? "").LastIndexOf('-'); if (cut < 1) return;
            string key = v.Substring(0, cut), what = v.Substring(cut + 1); int level = -1;
            if (what != "m" && (!int.TryParse(what, out level) || level < 0 || level > 100)) return;
            lock (gate) todo.Enqueue(() => SetVolume(key, level));
            wake.Set();
        }

        public void Dispose() { closing = true; wake.Set(); }

        void Loop()
        {
            while (!closing)
            {
                bool watched; lock (gate) watched = DateTime.UtcNow < until || todo.Count > 0;
                if (!watched) { wake.WaitOne(); continue; }
                try
                {
                    bool acted = false;
                    while (true) { Action a; lock (gate) a = todo.Count > 0 ? todo.Dequeue() : null; if (a == null) break; a(); acted = true; }
                    if (acted) Thread.Sleep(120);       // el reproductor tarda un instante en publicar el cambio
                    if (resend) { resend = false; artKey = null; }
                }
                catch (Exception ex) { Log.Write("Orden de sonido", ex); }
                try { ReadPlayer(); } catch (Exception ex) { Log.Write("Qué está sonando", ex); if (!mediaBroken) { mediaBroken = true; monitor.Emit(new { type = "mediaState", now = (object)null, error = true }); } manager = null; }
                try { ReadVolumes(); } catch (Exception ex) { Log.Write("Volúmenes", ex); }
                wake.WaitOne(1000);
            }
        }

        // ---- Reproductor ----

        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            var t = op.AsTask(); if (!t.Wait(4000)) throw new TimeoutException("Windows no responde"); return t.Result;
        }

        void ReadPlayer()
        {
            if (manager == null) manager = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            var all = manager.GetSessions(); var current = manager.GetCurrentSession();
            Func<Player, bool> plays = s => s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            // Manda lo que suena; si no suena nada, lo último que se pausó
            player = current != null && plays(current) ? current : all.FirstOrDefault(plays) ?? current ?? all.FirstOrDefault();
            if (player == null) { artKey = null; monitor.Emit(new { type = "mediaState", now = (object)null }); return; }

            var info = player.GetPlaybackInfo(); var time = player.GetTimelineProperties(); var c = info.Controls;
            GlobalSystemMediaTransportControlsSessionMediaProperties p;
            try { p = Wait(player.TryGetMediaPropertiesAsync()); } catch (AggregateException) { return; }     // está cambiando de canción
            bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            double dur = (time.EndTime - time.StartTime).TotalSeconds, pos = (time.Position - time.StartTime).TotalSeconds;
            if (playing && dur > 0) pos += Math.Max(0, (DateTimeOffset.UtcNow - time.LastUpdatedTime).TotalSeconds) * (info.PlaybackRate ?? 1);
            mediaBroken = false;
            monitor.Emit(new
            {
                type = "mediaState",
                now = new { app = AppName(player.SourceAppUserModelId), title = p.Title ?? "", artist = p.Artist ?? "", playing, pos = Math.Round(Math.Max(0, Math.Min(pos, dur)), 1), dur = Math.Round(dur, 1),
                    toggle = c.IsPlayPauseToggleEnabled || c.IsPlayEnabled || c.IsPauseEnabled, next = c.IsNextEnabled, prev = c.IsPreviousEnabled, seek = c.IsPlaybackPositionEnabled && dur > 0 }
            });
            // La carátula puede llegar un poco después que el título: por eso cuenta si la hay o no
            string key = player.SourceAppUserModelId + "|" + p.Title + "|" + p.Artist + "|" + (p.Thumbnail != null);
            if (key == artKey) return;
            string img = null;
            if (p.Thumbnail != null) try { img = Art(p.Thumbnail); } catch (Exception ex) { Log.Write("Carátula de la canción", ex); }
            artKey = key; monitor.Emit(new { type = "mediaArt", img });
        }

        static string Art(Windows.Storage.Streams.IRandomAccessStreamReference r)
        {
            using (var raw = Wait(r.OpenReadAsync())) using (var s = raw.AsStreamForRead()) using (var src = Image.FromStream(s))
            {
                int side = Math.Min(src.Width, src.Height);      // cuadrada: en los vídeos se recortan los lados
                using (var bmp = new Bitmap(200, 200, PixelFormat.Format24bppRgb)) using (var ms = new MemoryStream())
                {
                    using (var g = Graphics.FromImage(bmp)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(src, new Rectangle(0, 0, 200, 200), new Rectangle((src.Width - side) / 2, (src.Height - side) / 2, side, side), GraphicsUnit.Pixel); }
                    bmp.Save(ms, ImageFormat.Jpeg); return "data:image/jpeg;base64," + Convert.ToBase64String(ms.ToArray());
                }
            }
        }

        static string AppName(string id)
        {
            id = id ?? "";
            if (id.StartsWith("Chrome")) return "Google Chrome";
            if (id.IndexOf("msedgewebview", StringComparison.OrdinalIgnoreCase) >= 0) return ChatDock.VideoOpen ? "YouTube" : L.T("Navegador integrado");
            if (id.StartsWith("MSEdge")) return "Microsoft Edge";
            if (id == "308046B0AF4A39CB" || id.StartsWith("Firefox")) return "Firefox";
            if (id.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0) return "Spotify";
            if (id.IndexOf("ZuneMusic", StringComparison.OrdinalIgnoreCase) >= 0) return L.T("Reproductor multimedia");
            int bang = id.IndexOf('!'); if (bang > 0) id = id.Substring(0, bang).Split('_')[0].Split('.').Last();
            return id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? id.Substring(0, id.Length - 4) : id;
        }

        void Control(string v)
        {
            var p = player; if (p == null) return; double s;
            if (v == "play") Wait(p.TryTogglePlayPauseAsync());
            else if (v == "next") Wait(p.TrySkipNextAsync());
            else if (v == "prev") Wait(p.TrySkipPreviousAsync());
            else if (v.StartsWith("seek-") && double.TryParse(v.Substring(5), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out s) && s < 1e6)
                Wait(p.TryChangePlaybackPositionAsync((long)(s * 1e7) + p.GetTimelineProperties().StartTime.Ticks));
        }

        // ---- Mezclador de volumen ----

        sealed class Line { public string Id, Name; public float Volume; public bool Mute = true, Active; }

        /// <summary>Recorre los programas con sonido. El segundo dato es su clave y el tercero, su línea en el mezclador.</summary>
        void Each(Action<IAudioEndpointVolume> master, Action<string, string, string, ISimpleAudioVolume, bool> each)
        {
            var made = new List<object>();
            try
            {
                var en = (IMMDeviceEnumerator)new MMDeviceEnumerator(); made.Add(en);
                IMMDevice dev; if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return; made.Add(dev);     // no hay altavoces
                object o; Guid g = typeof(IAudioEndpointVolume).GUID;
                Marshal.ThrowExceptionForHR(dev.Activate(ref g, 23, IntPtr.Zero, out o)); made.Add(o); master((IAudioEndpointVolume)o);
                g = typeof(IAudioSessionManager2).GUID;
                Marshal.ThrowExceptionForHR(dev.Activate(ref g, 23, IntPtr.Zero, out o)); made.Add(o);
                IAudioSessionEnumerator list; Marshal.ThrowExceptionForHR(((IAudioSessionManager2)o).GetSessionEnumerator(out list)); made.Add(list);
                int n; list.GetCount(out n); var owners = monitor.Owners;
                for (int i = 0; i < n; i++)
                {
                    IAudioSessionControl2 s; if (list.GetSession(i, out s) != 0 || s == null) continue; made.Add(s);
                    int state, pid; s.GetState(out state); s.GetProcessId(out pid);
                    if (state == 2) continue;       // el programa ya se cerró
                    string id, name; KeyValuePair<string, string> who;
                    if (s.IsSystemSoundsSession() == 0) { id = "sistema"; name = L.T("Avisos de Windows"); }
                    else if (owners.TryGetValue(pid, out who)) { id = who.Key; name = who.Value; }
                    else continue;
                    each(id, id == "sistema" ? id : Launcher.ShortId(id), name, (ISimpleAudioVolume)s, state == 1);
                }
            }
            finally { for (int i = made.Count - 1; i >= 0; i--) try { Marshal.ReleaseComObject(made[i]); } catch (InvalidComObjectException) { } }
        }

        void ReadVolumes()
        {
            object master = null; var lines = new Dictionary<string, Line>();
            Each(m =>
            {
                float v; bool mute; m.GetMasterVolumeLevelScalar(out v); m.GetMute(out mute);
                master = new { v = (int)Math.Round(v * 100), mute };
            }, (id, key, name, vol, active) =>
            {
                Line l; if (!lines.TryGetValue(key, out l)) lines[key] = l = new Line { Id = id, Name = name };
                float v; bool mute; vol.GetMasterVolume(out v); vol.GetMute(out mute);
                l.Volume = Math.Max(l.Volume, v); l.Mute &= mute; l.Active |= active;
            });
            monitor.Emit(new
            {
                type = "mediaVol", master,
                apps = lines.OrderBy(l => l.Key == "sistema").ThenByDescending(l => l.Value.Active).ThenBy(l => l.Value.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(l => new { key = l.Key, id = l.Value.Id, name = l.Value.Name, v = (int)Math.Round(l.Value.Volume * 100), mute = l.Value.Mute, on = l.Value.Active })
            });
        }

        void SetVolume(string key, int level)
        {
            Guid none = Guid.Empty; bool? mute = null;       // varias líneas de un programa cambian todas a la vez
            Each(m =>
            {
                if (key != "master") return;
                bool was; m.GetMute(out was);
                if (level < 0) m.SetMute(!was, ref none); else { m.SetMasterVolumeLevelScalar(level / 100f, ref none); if (was && level > 0) m.SetMute(false, ref none); }
            }, (id, k, name, vol, active) =>
            {
                if (k != key) return;
                bool was; vol.GetMute(out was);
                if (level < 0) { if (mute == null) mute = !was; vol.SetMute(mute.Value, ref none); }
                else { vol.SetMasterVolume(level / 100f, ref none); if (was && level > 0) vol.SetMute(false, ref none); }
            });
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr list); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr p); [PreserveSig] int UnregisterControlChangeNotify(IntPtr p); [PreserveSig] int GetChannelCount(out int n);
            [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx); [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
            [PreserveSig] int SetChannelVolumeLevel(int c, float db, ref Guid ctx); [PreserveSig] int SetChannelVolumeLevelScalar(int c, float v, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(int c, out float db); [PreserveSig] int GetChannelVolumeLevelScalar(int c, out float v);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionManager2 { [PreserveSig] int GetAudioSessionControl(IntPtr g, int f, out IntPtr c); [PreserveSig] int GetSimpleAudioVolume(IntPtr g, int f, out IntPtr v); [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e); }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, out IAudioSessionControl2 s); }
        [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int s); [PreserveSig] int GetDisplayName(out IntPtr n); [PreserveSig] int SetDisplayName(IntPtr n, IntPtr c); [PreserveSig] int GetIconPath(out IntPtr p); [PreserveSig] int SetIconPath(IntPtr p, IntPtr c);
            [PreserveSig] int GetGroupingParam(out Guid g); [PreserveSig] int SetGroupingParam(IntPtr g, IntPtr c); [PreserveSig] int RegisterAudioSessionNotification(IntPtr p); [PreserveSig] int UnregisterAudioSessionNotification(IntPtr p);
            [PreserveSig] int GetSessionIdentifier(out IntPtr s); [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr s); [PreserveSig] int GetProcessId(out int pid); [PreserveSig] int IsSystemSoundsSession();
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISimpleAudioVolume { [PreserveSig] int SetMasterVolume(float v, ref Guid ctx); [PreserveSig] int GetMasterVolume(out float v); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
    }
}
