// Aston TV 15.0.2 — дистанционно и дисплей на Aiwa BMZ (USB 054C:014A, Micronas UAC3556B)
// Нужен е libusb-win32 с филтър върху уредбата (пакетът Aiwa-BMZ-Winamp-Win11 го слага).
// Работи само когато Winamp е затворен — иначе уредбата е на Winamp плъгина.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace AstonTV {
  sealed class Aiwa {
    [DllImport("libusb0.dll", CallingConvention = CallingConvention.Cdecl)] static extern void usb_init();
    [DllImport("libusb0.dll", CallingConvention = CallingConvention.Cdecl)] static extern int usb_find_busses();
    [DllImport("libusb0.dll", CallingConvention = CallingConvention.Cdecl)] static extern int usb_find_devices();
    [DllImport("libusb0.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr usb_get_busses();
    [DllImport("libusb0.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr usb_open(IntPtr dev);
    [DllImport("libusb0.dll", CallingConvention = CallingConvention.Cdecl)] static extern int usb_close(IntPtr h);
    [DllImport("libusb0.dll", CallingConvention = CallingConvention.Cdecl)] static extern int usb_control_msg(IntPtr h, int type, int req, int val, int idx, byte[] buf, int size, int timeout);

    const int BOX = 0xA5F0, BELL = 0xA5EF, MODE = 0xA5EE, OUTBOX = 0xA600;
    readonly Func<string, string> eval;      // изпълнява JS в приложението (UI нишка), връща JSON
    IntPtr h = IntPtr.Zero; bool dead, notFoundLogged, waLogged; Thread th;
    // опашка към уредбата: (код, данни); етикет 1..127; потвърждение = съобщение L=1 с етикета
    readonly List<(int code, byte[] data)> q = new(); int tag, cur; DateTime sent = DateTime.MinValue; int tries;
    Dictionary<string, object> last; DateTime lastState = DateTime.MinValue, lastCh = DateTime.MinValue;

    public Aiwa(Func<string, string> eval) { this.eval = eval; }
    // дневник: %TEMP%\aston-aiwa-log.txt (първите 300 реда след старт)
    static int nlog; static readonly string logf = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aston-aiwa-log.txt");
    static void Log(string t) {
      if (nlog++ > 300) return;
      try { if (nlog == 1) System.IO.File.WriteAllText(logf, ""); System.IO.File.AppendAllText(logf, DateTime.Now.ToString("HH:mm:ss.fff ") + t + "\r\n"); } catch { }
    }
    public void Start() { Log("старт " + (Environment.Is64BitProcess ? "x64" : "x86")); th = new Thread(Loop) { IsBackground = true, Name = "Aiwa" }; th.Start(); }

    byte[] Get(int a, int n) { var b = new byte[n]; int r = usb_control_msg(h, 0xC0, 5, 0, a, b, n, 500); if (r < 0) throw new Exception("usb " + r); return b; }
    void Set(int a, params byte[] d) { int r = usb_control_msg(h, 0x40, 4, 0, a, d, d.Length, 500); if (r < 0) throw new Exception("usb " + r); }

    static bool WinampOn() { try { return Process.GetProcessesByName("winamp").Length > 0 || Process.GetProcessesByName("wacup").Length > 0; } catch { return false; } }   // Winamp или WACUP

    bool Open() {
      if (h != IntPtr.Zero) return true;
      try { usb_init(); usb_find_busses(); usb_find_devices(); }
      catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException) { Log("няма libusb-win32: " + e.Message); dead = true; return false; }   // няма libusb-win32 — Aiwa не се ползва
      var seen = new StringBuilder(); int nb = 0;
      for (var b = usb_get_busses(); b != IntPtr.Zero; b = Marshal.ReadIntPtr(b), nb++)
        for (var d = Marshal.ReadIntPtr(b, 2 * IntPtr.Size + 512); d != IntPtr.Zero; d = Marshal.ReadIntPtr(d)) {
          int o = 3 * IntPtr.Size + 512;                     // usb_device.descriptor
          if (Marshal.ReadByte(d, o) != 18 || Marshal.ReadByte(d, o + 1) != 1) {    // друга подредба — търсим дескриптора
            o = -1; for (int x = 2 * IntPtr.Size + 256; x < 2 * IntPtr.Size + 1100; x++) if (Marshal.ReadByte(d, x) == 18 && Marshal.ReadByte(d, x + 1) == 1 && Marshal.ReadByte(d, x + 3) <= 3) { o = x; break; }
            if (o < 0) continue;
          }
          seen.Append(((ushort)Marshal.ReadInt16(d, o + 8)).ToString("X4") + ":" + ((ushort)Marshal.ReadInt16(d, o + 10)).ToString("X4") + " ");
          if ((ushort)Marshal.ReadInt16(d, o + 8) != 0x054C || (ushort)Marshal.ReadInt16(d, o + 10) != 0x014A) continue;
          h = usb_open(d);
          if (h == IntPtr.Zero) return false;
          try {   // като стария драйвер: A5D1=01, B08C=0B, A184=C0; PC режим A5EE bit0
            Set(0xA5D1, 0x01); Set(0xB08C, 0x0B); Set(0xA184, 0xC0);
            Set(MODE, (byte)(Get(MODE, 1)[0] | 1));
          } catch { Close(); return false; }
          q.Clear(); sent = DateTime.MinValue; last = null;
          Log("Aiwa свързана, PC режим включен");
          return true;
        }
      if (!notFoundLogged) { notFoundLogged = true; Log("Aiwa не е намерена. Шини: " + nb + ", устройства през libusb: " + (seen.Length > 0 ? seen.ToString() : "няма")); }
      return false;
    }
    void Close() { if (h != IntPtr.Zero) { try { usb_close(h); } catch { } h = IntPtr.Zero; } }

    void Loop() {
      while (!dead) {
        try {
          if (WinampOn()) { if (!waLogged) { waLogged = true; Log("Winamp/WACUP е отворен — уредбата е негова, чакам"); } Close(); Thread.Sleep(3000); continue; }
          waLogged = false;
          if (!Open()) { Thread.Sleep(5000); continue; }
          var box = Get(BOX, 15);
          int L = box[1];
          if (L > 0 && L + 3 >= 4 && L + 3 <= 15 && box[L + 2] == box[0] && (box[0] & 0x80) == 0) {
            Set(BOX, new byte[15]);
            try { Handle(box[0], L, box.AsSpan(2, L).ToArray()); } finally { Set(BELL, 0x40); }
          }
          if (DateTime.Now - lastState > TimeSpan.FromMilliseconds(700)) { lastState = DateTime.Now; Diff(); }
          Pump();
          Thread.Sleep(40);
        } catch (Exception e) { Log("грешка: " + e.Message); Close(); Thread.Sleep(3000); }
      }
    }

    void Handle(int t, int L, byte[] d) {
      if (L == 1) {   // потвърждение за наше съобщение
        if ((d[0] & 0x80) != 0 && q.Count > 0 && sent != DateTime.MinValue && t == cur) { q.RemoveAt(0); sent = DateTime.MinValue; }
        return;
      }
      int k = d[0] | d[1] << 8;
      if (k == 0) {   // „има ли PC?“ — отговаряме винаги (и без пуснат канал), иначе уредбата не праща бутоните
        if (q.Count == 0) { var s = State() ?? Idle(); Full(s); last = s; Log("уредбата пита за PC — пратено състояние: " + s["ch"] + " / " + s["title"]); }
        return;
      }
      Log("бутон 0x" + k.ToString("X2") + " L=" + L);
      string a = k switch { 0x10 => "play", 0x11 => "pause", 0x12 => "stop", 0x15 => "next", 0x16 => "prev", 0x13 => "chup", 0x14 => "chdn", _ => null };
      if ((a == "chup" || a == "chdn") && DateTime.Now - lastCh < TimeSpan.FromMilliseconds(600)) return;   // ⏩/⏪ се повтарят докато се държат
      if (a == "chup" || a == "chdn") lastCh = DateTime.Now;
      if (a != null) { var r = eval("window.astonBridge?(astonBridge.key('" + a + "'),'ok'):'no-bridge'"); Log("  → " + a + " : " + r); }
      else if (k == 0x1A && L >= 4) eval("window.astonBridge&&astonBridge.key('num'," + (d[2] | d[3] << 8) + ")");   // номер от дистанционното = номер на канал
    }

    // ---------- към дисплея ----------
    Dictionary<string, object> State() {
      try {
        var js = eval("JSON.stringify(window.astonBridge?astonBridge.now():null)");
        if (string.IsNullOrEmpty(js) || js == "null") return null;
        var s = JsonSerializer.Deserialize<string>(js);   // ExecuteScript връща JSON низ
        if (string.IsNullOrEmpty(s) || s == "null") return null;
        var e = JsonDocument.Parse(s).RootElement; var r = new Dictionary<string, object>();
        r["num"] = e.TryGetProperty("num", out var v) ? v.GetInt32() : 0; r["count"] = e.TryGetProperty("count", out v) ? v.GetInt32() : 0;
        r["ch"] = e.TryGetProperty("ch", out v) ? v.GetString() : ""; r["title"] = e.TryGetProperty("title", out v) ? v.GetString() : "";
        r["pos"] = e.TryGetProperty("pos", out v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        r["dur"] = e.TryGetProperty("dur", out v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        r["paused"] = e.TryGetProperty("paused", out v) && v.GetBoolean();
        return r;
      } catch { return null; }
    }
    static Dictionary<string, object> Idle() => new() { ["num"] = 0, ["count"] = 0, ["ch"] = "ASTON TV", ["title"] = "", ["pos"] = 0, ["dur"] = 0, ["paused"] = true };
    static byte Flags(Dictionary<string, object> s) => (byte)((bool)s["paused"] ? 2 : 1);
    static byte[] W(int v) => new[] { (byte)(v & 0xFF), (byte)(v >> 8 & 0xFF) };
    static readonly string Cyr = "абвгдежзийклмнопрстуфхцчшщъьюяАБВГДЕЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЬЮЯ";
    static readonly string[] Lat = "a b v g d e zh z i y k l m n o p r s t u f h ts ch sh sht a y yu ya A B V G D E Zh Z I Y K L M N O P R S T U F H Ts Ch Sh Sht A Y Yu Ya".Split(' ');
    static byte[] Lcd(string t) {
      var sb = new StringBuilder();
      foreach (var c in t ?? "") { int i = Cyr.IndexOf(c); sb.Append(i >= 0 ? Lat[i] : c < 128 ? c.ToString() : "?"); }
      var b = Encoding.ASCII.GetBytes(sb.ToString()); return b.Length > 64 ? b.AsSpan(0, 64).ToArray() : b;
    }
    void Add(int code, IEnumerable<byte> d) => q.Add((code, new List<byte>(d).ToArray()));
    void Full(Dictionary<string, object> s) {
      q.Clear(); sent = DateTime.MinValue;
      var a = new List<byte> { 200, 0, Flags(s) }; a.AddRange(W((int)s["num"])); a.AddRange(W((int)s["count"])); a.AddRange(new byte[] { 0, 0, 0 }); a.AddRange(W(1)); a.AddRange(W(1));
      Add(0x0000, a); Track(s);
      var n = Lcd("ASTON TV"); var p = new List<byte>(W(1)); p.AddRange(W(1)); p.Add(Flags(s)); p.Add((byte)n.Length); p.AddRange(n); Add(0x0015, p);
    }
    void Track(Dictionary<string, object> s) {
      byte[] f = Lcd("CH " + s["num"]), t = Lcd((string)s["title"]), ar = Lcd((string)s["ch"]);
      var a = new List<byte>(W((int)s["num"])); a.AddRange(W((int)s["count"])); a.AddRange(new byte[] { 0, 0, 0, Flags(s), (byte)f.Length, (byte)t.Length, (byte)ar.Length });
      a.AddRange(f); a.AddRange(t); a.AddRange(ar); Add(0x0014, a); Time(s);
    }
    void Time(Dictionary<string, object> s) {
      int p = (int)s["pos"], d = (int)s["dur"], r = Math.Max(0, d - p);
      Add(0x0011, new byte[] { (byte)(p / 60 % 60), 0, (byte)(p % 60), (byte)(r / 60 % 60), 0, (byte)(r % 60) });
    }
    void Diff() {
      if (last == null) return;
      var s = State() ?? Idle();
      if (Flags(s) != Flags(last)) Add(0x0013, new[] { Flags(s) });
      if ((int)s["num"] != (int)last["num"] || (string)s["title"] != (string)last["title"] || (string)s["ch"] != (string)last["ch"]) Track(s);
      else if (q.Count == 0 && (int)s["pos"] != (int)last["pos"]) Time(s);
      last = s;
    }
    void Pump() {
      if (q.Count == 0) return;
      if (sent != DateTime.MinValue && DateTime.Now - sent < TimeSpan.FromSeconds(1)) return;
      if (sent != DateTime.MinValue) { if (++tries > 3) { q.RemoveAt(0); sent = DateTime.MinValue; return; } }
      else { tag = tag % 0x7F + 1; cur = tag; tries = 0; }
      var (code, d) = q[0];
      var m = new List<byte> { (byte)(cur | 0x80), (byte)(d.Length + 2), (byte)(code & 0xFF), (byte)(code >> 8) }; m.AddRange(d);
      Set(OUTBOX, m.ToArray()); Set(BELL, 0x80); sent = DateTime.Now;
    }
  }
}
