using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Wattrunner
{
    /// <summary>
    /// Pasa los datos al fondo de Wallpaper Engine. Solo escucha dentro de este PC (127.0.0.1) y exige
    /// una clave: sin ella, cualquier web abierta en el navegador podría ver qué programas se usan.
    /// </summary>
    internal sealed class WallpaperServer : IDisposable
    {
        readonly int Port;
        static readonly string[] Orders = { "ajustes", "elevate", "casa", "luz", "servidor", "web", "red", "abrir", "rueda", "juegos", "musica", "volumen", "cine", "equipo", "chat", "ahorro", "fallo", "consumo", "panel", "noticia" };
        const int MaxClients = 8, MaxQueue = 40;

        readonly Monitor monitor;
        readonly Action<string, string> command;
        readonly byte[] key;
        TcpListener listener;
        int clients;
        volatile bool closing;
        int viewers;
        /// <summary>Fondos conectados ahora mismo.</summary>
        public int Viewers { get { return Volatile.Read(ref viewers); } }

        /// <summary>Algún fondo se ha conectado: al cerrar la ventana hay que seguir en segundo plano.</summary>
        public volatile bool EverConnected;

        public WallpaperServer(Monitor monitor, int port, Action<string, string> command)
        {
            Port = port;
            this.monitor = monitor; this.command = command;
            key = Encoding.ASCII.GetBytes(LoadKey());
        }

        internal static string LoadKey()
        {
            string path = Path.Combine(Config.DataDir, "clave.txt");
            try { if (File.Exists(path)) { string k = File.ReadAllText(path).Trim(); if (k.Length >= 32) return k; } }
            catch (Exception ex) { Log.Write("No se pudo leer clave.txt", ex); }
            var raw = new byte[24];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(raw);
            string fresh = BitConverter.ToString(raw).Replace("-", "").ToLowerInvariant();
            try { Directory.CreateDirectory(Config.DataDir); File.WriteAllText(path, fresh); }
            catch (Exception ex) { Log.Write("No se pudo guardar clave.txt", ex); }
            return fresh;
        }

        public void Start()
        {
            try { listener = new TcpListener(IPAddress.Loopback, Port); listener.Start(); }
            catch (SocketException ex) { listener = null; Log.Write("El puerto " + Port + " está ocupado: el fondo de pantalla no recibirá datos", ex); return; }
            new Thread(Accept) { IsBackground = true, Name = "Fondo" }.Start();
        }

        void Accept()
        {
            while (!closing)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); }
                catch (SocketException) { if (closing) return; continue; }
                catch (ObjectDisposedException) { return; }
                if (Volatile.Read(ref clients) >= MaxClients) { c.Close(); continue; }
                Interlocked.Increment(ref clients);
                new Thread(() =>
                {
                    try { using (c) Serve(c); }
                    catch (IOException) { /* el fondo se ha cerrado o recargado */ }
                    catch (SocketException) { }
                    catch (Exception ex) { Log.Write("Conexión del fondo", ex); }
                    finally { Interlocked.Decrement(ref clients); }
                }) { IsBackground = true }.Start();
            }
        }

        void Serve(TcpClient c)
        {
            c.ReceiveTimeout = 3000; c.SendTimeout = 5000; c.NoDelay = true;
            NetworkStream s = c.GetStream();
            string head = ReadHead(s);
            if (head == null) return;
            string[] lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None), first = lines[0].Split(' ');
            if (first.Length < 2) return;

            bool host = false;
            foreach (string l in lines) if (l.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) host = l.Substring(5).Trim() == "127.0.0.1:" + Port;
            int q = first[1].IndexOf('?');
            string path = q < 0 ? first[1] : first[1].Substring(0, q);
            var args = new Dictionary<string, string>();
            if (q >= 0) foreach (string p in first[1].Substring(q + 1).Split('&')) { int e = p.IndexOf('='); if (e > 0) args[p.Substring(0, e)] = p.Substring(e + 1); }
            string k; args.TryGetValue("k", out k);
            if (!host || !SameKey(k)) { Reply(s, "403 Forbidden"); return; }

            if (first[0] == "GET" && path == "/datos") Stream(s);
            else if (first[0] == "POST" && path == "/orden")
            {
                string what, v; args.TryGetValue("que", out what); args.TryGetValue("v", out v);
                if (Array.IndexOf(Orders, what) >= 0) { command(what, Uri.UnescapeDataString(v ?? "")); Reply(s, "204 No Content"); }
                else Reply(s, "400 Bad Request");
            }
            else Reply(s, "404 Not Found");
        }

        static string ReadHead(NetworkStream s)
        {
            var buf = new byte[8192]; int n = 0;
            while (n < buf.Length)
            {
                int r = s.Read(buf, n, buf.Length - n);
                if (r <= 0) return null;
                n += r;
                string t = Encoding.ASCII.GetString(buf, 0, n);
                int end = t.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (end >= 0) return t.Substring(0, end);
            }
            return null;
        }

        bool SameKey(string k)
        {
            if (k == null || k.Length != key.Length) return false;
            int diff = 0;
            for (int i = 0; i < key.Length; i++) diff |= key[i] ^ k[i];
            return diff == 0;
        }

        static void Reply(NetworkStream s, string status)
        {
            byte[] b = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nAccess-Control-Allow-Origin: *\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            s.Write(b, 0, b.Length);
        }

        void Stream(NetworkStream s)
        {
            byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nCache-Control: no-store\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n");
            s.Write(h, 0, h.Length);
            EverConnected = true;
            using (var queue = new BlockingCollection<string>())
            {
                // Si Wallpaper Engine pausa el fondo, sobran lecturas: se tiran en vez de acumularse.
                Action<string> push = m => { try { if (queue.Count < MaxQueue) queue.Add(m); } catch (ObjectDisposedException) { } };
                monitor.Subscribe(push); Interlocked.Increment(ref viewers);
                try
                {
                    while (!closing)
                    {
                        string m;
                        if (!queue.TryTake(out m, 5000)) m = null;
                        byte[] b = Encoding.UTF8.GetBytes(m == null ? ":\n\n" : "data: " + m + "\n\n");
                        s.Write(b, 0, b.Length);
                    }
                }
                finally { Interlocked.Decrement(ref viewers); monitor.Unsubscribe(push); }
            }
        }

        public void Dispose() { closing = true; if (listener != null) listener.Stop(); }
    }
}
