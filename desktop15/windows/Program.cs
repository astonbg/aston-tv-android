// Aston TV 15 за Windows 11 — WebView2 обвивка; приложението идва от сървъра и се обновява само
using System;
using System.Drawing;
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
      c.Settings.UserAgent = c.Settings.UserAgent + " AstonDesktop/15.0.0";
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
