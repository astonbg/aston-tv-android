// Aston TV 15 за macOS (iMac) — WKWebView обвивка; приложението идва от сървъра и се обновява само
import Cocoa
import WebKit
import CryptoKit

let PUBLIC_URL = URL(string: "https://tv.astonserver.eu/tv6/")!
let LAN_URL = URL(string: "http://10.10.10.179:8416/tv6/")!
let APP_CODE = 1506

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
        cfg.applicationNameForUserAgent = "Version/17.0 Safari/605.1.15 AstonDesktop/15.0.6"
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
        DispatchQueue.main.asyncAfter(deadline: .now() + 20) { self.checkUpdate() }
    }
    // 15.0.6: сигурно обновяване — само HTTPS, задължителен SHA-256 и подписан (ECDSA P-256) запис във version.json
    static let updKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE9UPmvaoH7IlI3Anm4vUKI5mAXifUI+Xhv+BZLbkVF6sATucg3VdPDvu6xd/Cq9VWGK15QyU5aFuly7VzpVL53Q=="
    static let updHosts: Set<String> = ["github.com", "tv.astonserver.eu"]
    static func verifyUpdate(plat: String, code: Int, name: String, url: String, sha: String, sig: String) -> Bool {
        guard let kd = Data(base64Encoded: updKey), let sd = Data(base64Encoded: sig),
              let key = try? P256.Signing.PublicKey(derRepresentation: kd),
              let s = try? P256.Signing.ECDSASignature(derRepresentation: sd) else { return false }
        let msg = "AstonTV-update|\(plat)|\(code)|\(name)|\(url)|\(sha.lowercased())"
        return key.isValidSignature(s, for: Data(msg.utf8))
    }
    func checkUpdate() {
        guard let u = URL(string: "https://tv.astonserver.eu/apk/version.json?\(Int(Date().timeIntervalSince1970))") else { return }
        URLSession.shared.dataTask(with: u) { d, _, e in
            guard e == nil, let d = d, let j = try? JSONSerialization.jsonObject(with: d) as? [String: Any],
                  let m = j["mac"] as? [String: Any], let code = m["code"] as? Int, code > APP_CODE,
                  let name = m["name"] as? String, let url = m["url"] as? String,
                  let sha = m["sha256"] as? String, sha.count == 64, let sig = m["sig"] as? String,
                  let du = URL(string: url), du.scheme == "https", let host = du.host, AppDelegate.updHosts.contains(host),
                  AppDelegate.verifyUpdate(plat: "mac", code: code, name: name, url: url, sha: sha, sig: sig) else { return }
            DispatchQueue.main.async { self.askUpdate(name: name, url: du, sha: sha, notes: m["notes"] as? String ?? "") }
        }.resume()
    }
    func askUpdate(name: String, url: URL, sha: String, notes: String) {
        let a = NSAlert(); a.messageText = "Има нова версия на Aston TV: \(name)"
        a.informativeText = (notes.isEmpty ? "" : notes + "\n\n") + "Да се инсталира ли сега? Приложението ще се затвори и отвори само."
        a.addButton(withTitle: "Обнови"); a.addButton(withTitle: "По-късно")
        guard a.runModal() == .alertFirstButtonReturn else { return }
        URLSession.shared.dataTask(with: url) { d, r, e in
            guard let d = d, e == nil, r?.url?.scheme == "https" else { self.fail("Свалянето не стана: \(e?.localizedDescription ?? "")"); return }
            let h = SHA256.hash(data: d).map { String(format: "%02x", $0) }.joined()
            if h != sha.lowercased() { self.fail("Свалената версия не съвпада с контролната сума — обновяването е спряно."); return }
            let dir = FileManager.default.temporaryDirectory.appendingPathComponent("aston-upd-\(UUID().uuidString)")
            try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
            let dmg = dir.appendingPathComponent("AstonTV.dmg")
            do { try d.write(to: dmg) } catch { self.fail("Не мога да запиша файла."); return }
            DispatchQueue.main.async { self.install(dmg: dmg) }
        }.resume()
    }
    func fail(_ t: String) { DispatchQueue.main.async { let a = NSAlert(); a.messageText = "Aston TV"; a.informativeText = t; a.runModal() } }
    func run(_ p: String, _ args: [String]) -> Int32 {
        let t = Process(); t.executableURL = URL(fileURLWithPath: p); t.arguments = args
        do { try t.run() } catch { return -1 }
        t.waitUntilExit(); return t.terminationStatus
    }
    func install(dmg: URL) {
        let mnt = FileManager.default.temporaryDirectory.appendingPathComponent("aston-upd-\(Int(Date().timeIntervalSince1970))").path
        let dest = Bundle.main.bundlePath
        guard run("/usr/bin/hdiutil", ["attach", "-nobrowse", "-readonly", "-quiet", "-mountpoint", mnt, dmg.path]) == 0 else { NSWorkspace.shared.open(dmg); return }
        let src = mnt + "/Aston TV.app"
        let tmp = dest + ".new"
        try? FileManager.default.removeItem(atPath: tmp)
        let ok = run("/usr/bin/ditto", [src, tmp]) == 0
        _ = run("/usr/bin/hdiutil", ["detach", "-quiet", mnt])
        guard ok, FileManager.default.isWritableFile(atPath: (dest as NSString).deletingLastPathComponent) else {
            try? FileManager.default.removeItem(atPath: tmp)
            NSWorkspace.shared.open(dmg)
            fail("Отвори се новата версия — плъзни „Aston TV“ в Applications и избери Replace."); return
        }
        // подмяната и новото пускане стават след като това копие се затвори
        let sh = "sleep 1; rm -rf \"\(dest)\" && mv \"\(tmp)\" \"\(dest)\" && open \"\(dest)\""
        let t = Process(); t.executableURL = URL(fileURLWithPath: "/bin/sh"); t.arguments = ["-c", sh]
        try? t.run()
        NSApp.terminate(nil)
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
