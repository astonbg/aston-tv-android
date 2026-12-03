// Aston TV 15 за Windows 11 — WebView2 обвивка; приложението идва от сървъра и се обновява само
using System;
using System.Drawing;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AstonTV {
  static class Program {
    [STAThread] static void Main() { ApplicationConfiguration.Initialize(); Application.Run(new MainForm()); }
  }
  sealed class MainForm : Form {
    const string PublicUrl = "https://tv.astonserver.eu/tv6/";
    const string LanUrl = "http://10.10.10.179:8416/tv6/";
    const int Code = 1504;
    readonly WebView2 web = new WebView2();
    bool triedLan, full;
    FormWindowState prevState; FormBorderStyle prevBorder;
    public MainForm() {
      Text = "Aston TV"; BackColor = Color.FromArgb(11, 14, 21); Width = 1440; Height = 860; StartPosition = FormStartPosition.CenterScreen;
      try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
      KeyPreview = true; KeyDown += OnKey;
      web.Dock = DockStyle.Fill; web.DefaultBackgroundColor = Color.FromArgb(11, 14, 21);
      Controls.Add(web);
      Load += async (s, e) => await Init();
    }
    async Task Init() {
      var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AstonTV", "WebView2");
      var opts = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required");
      CoreWebView2Environment env;
      try { env = await CoreWebView2Environment.CreateAsync(null, data, opts); }
      catch (Exception) {
        MessageBox.Show("Липсва Microsoft Edge WebView2 Runtime. Свали го от https://go.microsoft.com/fwlink/p/?LinkId=2124703 и пусни Aston TV пак.", "Aston TV", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Close(); return;
      }
      await web.EnsureCoreWebView2Async(env);
      var c = web.CoreWebView2;
      c.Settings.UserAgent = c.Settings.UserAgent + " AstonDesktop/15.0.4";
      c.Settings.AreDefaultContextMenusEnabled = false;
      c.Settings.IsStatusBarEnabled = false;
      c.Settings.AreDevToolsEnabled = false;
      c.ContainsFullScreenElementChanged += (s, e) => SetFull(c.ContainsFullScreenElement);
      c.NewWindowRequested += (s, e) => { e.Handled = true; Open(e.Uri); };
      c.NavigationStarting += (s, e) => {
        var u = new Uri(e.Uri);
        if ((u.Scheme == "http" || u.Scheme == "https") && !(u.Host.EndsWith("astonserver.eu") || u.Host == "10.10.10.179")) { e.Cancel = true; Open(e.Uri); }
      };
      c.NavigationCompleted += (s, e) => {
        if (e.IsSuccess) return;
        if (!triedLan) { triedLan = true; c.Navigate(LanUrl); return; }
        triedLan = false;
        c.NavigateToString("<html><body style='background:#0B0E15;color:#fff;font:16px Segoe UI;display:flex;align-items:center;justify-content:center;height:100vh;margin:0;text-align:center'><div><h2>Няма връзка със сървъра Aston TV</h2><p>Нов опит след 10 секунди…</p></div><script>setTimeout(function(){location.href='" + PublicUrl + "'},10000)</script></body></html>");
      };
      c.Navigate(PublicUrl);
      // 15.0.2: Aiwa уредба (ако има libusb-win32 и е свързана)
      new Aiwa(js => {
        try {
          if (IsDisposed) return null;
          var t = (Task<string>)Invoke(new Func<Task<string>>(() => web.CoreWebView2 != null ? web.CoreWebView2.ExecuteScriptAsync(js) : Task.FromResult<string>(null)));
          return t.Wait(1500) ? t.Result : null;   // чакаме във фоновата нишка; UI нишката е свободна
        } catch { return null; }
      }).Start();
      _ = Task.Run(async () => { await Task.Delay(20000); await CheckUpdate(); });
    }
    // 15.0.1: проверка за нова версия на приложението (Studio/сървърът: /apk/version.json → "win")
    async Task CheckUpdate() {
      try {
        using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        string js = null;
        foreach (var u in new[] { "https://tv.astonserver.eu/apk/version.json", "http://10.10.10.179:8416/apk/version.json" }) {
          try { js = await h.GetStringAsync(u + "?" + DateTime.Now.Ticks); break; } catch { }
        }
        if (js == null) return;
        var w = JsonDocument.Parse(js).RootElement.GetProperty("win");
        int code = w.GetProperty("code").GetInt32();
        if (code <= Code) return;
        string name = w.GetProperty("name").GetString(), url = w.GetProperty("url").GetString();
        string sha = w.TryGetProperty("sha256", out var sh) ? sh.GetString() : null, notes = w.TryGetProperty("notes", out var nt) ? nt.GetString() : "";
        var ask = (DialogResult)Invoke(new Func<DialogResult>(() => MessageBox.Show(this, "Има нова версия на Aston TV: " + name + (string.IsNullOrEmpty(notes) ? "" : "\n\n" + notes) + "\n\nДа се инсталира ли сега? Приложението ще се затвори и отвори само.", "Aston TV — обновяване", MessageBoxButtons.YesNo, MessageBoxIcon.Information)));
        if (ask != DialogResult.Yes) return;
        if (!url.StartsWith("http")) url = new Uri(new Uri("https://tv.astonserver.eu/"), url).ToString();
        var file = Path.Combine(Path.GetTempPath(), "AstonTV-Setup-" + name + ".exe");
        var data = await new HttpClient { Timeout = TimeSpan.FromMinutes(10) }.GetByteArrayAsync(url);
        if (!string.IsNullOrEmpty(sha) && !Convert.ToHexString(SHA256.HashData(data)).Equals(sha, StringComparison.OrdinalIgnoreCase)) {
          Invoke(new Action(() => MessageBox.Show(this, "Свалената версия не съвпада с контролната сума — обновяването е спряно.", "Aston TV", MessageBoxButtons.OK, MessageBoxIcon.Warning))); return;
        }
        await File.WriteAllBytesAsync(file, data);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS") { UseShellExecute = true });
        Invoke(new Action(() => Application.Exit()));
      } catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); }
    }
    static void Open(string url) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }
    void SetFull(bool on) {
      if (on == full) return; full = on;
      if (on) { prevState = WindowState; prevBorder = FormBorderStyle; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Normal; WindowState = FormWindowState.Maximized; }
      else { FormBorderStyle = prevBorder; WindowState = prevState; }
    }
    void OnKey(object s, KeyEventArgs e) {
      if (e.KeyCode == Keys.F11) { SetFull(!full); e.Handled = true; }
      else if (e.KeyCode == Keys.F5) { web.CoreWebView2?.Reload(); e.Handled = true; }
      else if (e.KeyCode == Keys.Escape && full) { SetFull(false); }
    }
  }
}
