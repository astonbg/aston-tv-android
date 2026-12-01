// Aston TV 15 за macOS (iMac) — WKWebView обвивка; приложението идва от сървъра и се обновява само
import Cocoa
import WebKit

let PUBLIC_URL = URL(string: "https://tv.astonserver.eu/tv6/")!
let LAN_URL = URL(string: "http://10.10.10.179:8416/tv6/")!

final class AppDelegate: NSObject, NSApplicationDelegate, WKNavigationDelegate, WKUIDelegate, NSWindowDelegate {
    var window: NSWindow!
    var web: WKWebView!
    var triedLan = false

    func applicationDidFinishLaunching(_ n: Notification) {
        let cfg = WKWebViewConfiguration()
        cfg.mediaTypesRequiringUserActionForPlayback = []
        cfg.allowsAirPlayForMediaPlayback = true
        cfg.websiteDataStore = .default()
        if #available(macOS 12.3, *) { cfg.preferences.isElementFullscreenEnabled = true }
        cfg.applicationNameForUserAgent = "Version/17.0 Safari/605.1.15 AstonDesktop/15.0.0"
        web = WKWebView(frame: .zero, configuration: cfg)
        web.navigationDelegate = self
        web.uiDelegate = self
        web.allowsBackForwardNavigationGestures = false
        web.setValue(false, forKey: "drawsBackground")
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1440, height: 860),
                          styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
                          backing: .buffered, defer: false)
        window.title = "Aston TV"
        window.titlebarAppearsTransparent = true
        window.backgroundColor = NSColor(red: 0.04, green: 0.05, blue: 0.08, alpha: 1)
        window.collectionBehavior = [.fullScreenPrimary]
        window.contentView = web
        window.delegate = self
        window.setFrameAutosaveName("AstonTVMain")
        if window.frame.width < 400 { window.center() }
        window.makeKeyAndOrderFront(nil)
        buildMenu()
        web.load(URLRequest(url: PUBLIC_URL))
        NSApp.activate(ignoringOtherApps: true)
    }
    func buildMenu() {
        let main = NSMenu()
        let appItem = NSMenuItem(); main.addItem(appItem)
        let appMenu = NSMenu()
        appMenu.addItem(withTitle: "За Aston TV", action: #selector(NSApplication.orderFrontStandardAboutPanel(_:)), keyEquivalent: "")
        appMenu.addItem(.separator())
        appMenu.addItem(withTitle: "Скрий Aston TV", action: #selector(NSApplication.hide(_:)), keyEquivalent: "h")
        appMenu.addItem(withTitle: "Изход", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        appItem.submenu = appMenu
        let viewItem = NSMenuItem(); main.addItem(viewItem)
        let viewMenu = NSMenu(title: "Изглед")
        viewMenu.addItem(withTitle: "Презареди", action: #selector(reload), keyEquivalent: "r")
        let fs = viewMenu.addItem(withTitle: "Цял екран", action: #selector(NSWindow.toggleFullScreen(_:)), keyEquivalent: "f")
        fs.keyEquivalentModifierMask = [.command, .control]
        viewMenu.addItem(withTitle: "Начало", action: #selector(goHome), keyEquivalent: "0")
        viewItem.submenu = viewMenu
        let editItem = NSMenuItem(); main.addItem(editItem)
        let edit = NSMenu(title: "Редакция")
        edit.addItem(withTitle: "Изрежи", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        edit.addItem(withTitle: "Копирай", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: "Постави", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: "Избери всичко", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        editItem.submenu = edit
        NSApp.mainMenu = main
    }
    @objc func reload() { web.reload() }
    @objc func goHome() { triedLan = false; web.load(URLRequest(url: PUBLIC_URL)) }
    func applicationShouldTerminateAfterLastWindowClosed(_ s: NSApplication) -> Bool { true }
    // интернет липсва → опит през домашната мрежа
    func webView(_ w: WKWebView, didFailProvisionalNavigation nav: WKNavigation!, withError e: Error) { fallback(e) }
    func webView(_ w: WKWebView, didFail nav: WKNavigation!, withError e: Error) { }
    func fallback(_ e: Error) {
        if !triedLan { triedLan = true; web.load(URLRequest(url: LAN_URL)); return }
        let html = "<html><body style='background:#0B0E15;color:#fff;font:16px -apple-system;display:flex;align-items:center;justify-content:center;height:100vh;margin:0;text-align:center'><div><h2>Няма връзка със сървъра Aston TV</h2><p style='opacity:.7'>\(e.localizedDescription)</p><p>Нов опит след 10 секунди…</p></div><script>setTimeout(function(){location.href='\(PUBLIC_URL.absoluteString)'},10000)</script></body></html>"
        triedLan = false
        web.loadHTMLString(html, baseURL: nil)
    }
    // външни връзки → браузъра
    func webView(_ w: WKWebView, decidePolicyFor a: WKNavigationAction, decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        if let u = a.request.url, let h = u.host, a.navigationType == .linkActivated,
           !(h.hasSuffix("astonserver.eu") || h == "10.10.10.179") {
            NSWorkspace.shared.open(u); decisionHandler(.cancel); return
        }
        decisionHandler(.allow)
    }
    func webView(_ w: WKWebView, createWebViewWith c: WKWebViewConfiguration, for a: WKNavigationAction, windowFeatures f: WKWindowFeatures) -> WKWebView? {
        if let u = a.request.url { NSWorkspace.shared.open(u) }
        return nil
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.regular)
app.run()
