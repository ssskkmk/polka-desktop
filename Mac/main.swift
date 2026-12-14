import Cocoa
import WebKit
import ServiceManagement

let testing = CommandLine.arguments.contains("--test")
final class Panel:NSPanel {
    override var canBecomeKey:Bool {true}
    override func performKeyEquivalent(with event:NSEvent) -> Bool {
        if event.modifierFlags.intersection(.deviceIndependentFlagsMask) == .command {
            let actions = ["a":"selectAll:","c":"copy:","v":"paste:","x":"cut:","z":"undo:"]
            if let action = actions[event.charactersIgnoringModifiers ?? ""] {
                return NSApp.sendAction(NSSelectorFromString(action),to:nil,from:self)
            }
        }
        return super.performKeyEquivalent(with:event)
    }
}
final class Polka:NSObject, NSApplicationDelegate, WKScriptMessageHandler, WKNavigationDelegate, NSDraggingSource {
    var store:Store!
    let keys = Keys()
    let board = NSPasteboard.general
    var seq = 0
    var target:NSRunningApplication?
    var status:NSStatusItem!
    var web:WKWebView!
    var panel:Panel!
    var effect = NSVisualEffectView()
    var settings:Row {store.state["settings"] as? Row ?? [:]}
    var edge:CGFloat = 1
    var layout:Row = [:]
    var lastClean = now
    var loaded = false
    var waitingForPaste = false
    var requestedPaste = false
    var downloadsChecked = false
    var waitingForDownloads = false
    var lastProbe:Double = 0
    var probingDownloads = false
    var downloadsDenied = false
    var warning = ""
    var dragEvent:NSEvent?
    func applicationDidFinishLaunching(_ note:Notification) {
        do {
            let root = testing ? fm.temporaryDirectory.appendingPathComponent(UUID().uuidString) :
                try fm.url(for:.applicationSupportDirectory,in:.userDomainMask,appropriateFor:nil,create:true).appendingPathComponent("PolkaDesktop")
            store = try Store(root)
            if testing {try selfTest()}
            else {
                status = NSStatusBar.system.statusItem(withLength:NSStatusItem.squareLength)
                status.button?.image = NSImage(systemSymbolName:"tray.full",accessibilityDescription:"Полка файлов")
                let menu = NSMenu()
                for (title,action) in [("Открыть полку",#selector(toggle)),("Выход",#selector(quit))] {
                    if title == "Выход" {menu.addItem(.separator());addOptions(menu);menu.addItem(.separator())}
                    let it = menu.addItem(withTitle:title,action:action,keyEquivalent:"")
                    it.target = self
                }
                status.menu = menu
                keys.callback = { [weak self] id in self?.hot(id) }
                do {try bindings()} catch {warning = error.localizedDescription}
                seq = board.changeCount
                RunLoop.main.add(Timer(timeInterval:0.35,repeats:true){[weak self] _ in self?.poll()},forMode:.common)
            }
            panel = Panel(contentRect:NSRect(x:0,y:0,width:1120,height:300),styleMask:[.borderless],backing:.buffered,defer:false)
            panel.isOpaque = false
            panel.backgroundColor = .clear
            panel.level = .floating
            panel.hidesOnDeactivate = false
            panel.collectionBehavior = [.moveToActiveSpace,.fullScreenAuxiliary]
            effect.wantsLayer = true
            effect.blendingMode = .behindWindow
            effect.material = .hudWindow
            effect.layer?.masksToBounds = true
            panel.contentView = effect
            let config = WKWebViewConfiguration()
            config.userContentController.add(self,name:"polka")
            web = WKWebView(frame:.zero,configuration:config)
            web.setValue(false,forKey:"drawsBackground")
            web.navigationDelegate = self
            effect.addSubview(web)
            layout = settings
            _ = resize()
            let ui = Bundle.main.resourceURL!.appendingPathComponent("ui")
            web.loadFileURL(ui.appendingPathComponent("panel.html"),allowingReadAccessTo:ui)
            NSEvent.addLocalMonitorForEvents(matching:[.leftMouseDragged]){[weak self] e in self?.dragEvent = e;return e}
            if testing {DispatchQueue.main.asyncAfter(deadline:.now()+20){print("WebKit timeout");exit(1)}}
        } catch {if testing {print(error);exit(1)};NSAlert(error:error).runModal();NSApp.terminate(nil)}
    }
    func selfTest() throws {
        let t = try store.snapshot(Data("Полка".utf8),text:"Полка")
        try store.add([t])
        guard store.clips.count == 1, fm.fileExists(atPath:url(t).path) else {throw fail("Lost active snapshot")}
        let board = NSPasteboard.withUniqueName()
        defer {board.releaseGlobally()}
        let a = store.root.appendingPathComponent("schedule.csv")
        let b = store.root.appendingPathComponent("memo.txt")
        try Data("10:00".utf8).write(to:a)
        try Data("09:50".utf8).write(to:b)
        let pair = [try store.item(a),try store.item(b)]
        let template = try store.kit(["name":"Участникам","files":pair])
        let persisted = try Store(store.root)
        let stored = try persisted.checked(persisted.kits.first?["files"] as? [Row] ?? [])
        guard stored.count==2, try Data(contentsOf:url(stored[0])) == Data("10:00".utf8),
              try Data(contentsOf:url(stored[1])) == Data("09:50".utf8),
              board.writeObjects(stored.map{url($0) as NSURL}),
              let items = board.readObjects(forClasses:[NSURL.self],options:[.urlReadingFileURLsOnly:true]) as? [URL],
              items.map({$0.lastPathComponent}) == ["schedule.csv","memo.txt"] else {throw fail("Two files on private pasteboard")}
        store.kits.removeAll{$0["id"] as? String == template["id"] as? String}
        try store.save()
        print("PASS: two saved file copies on private pasteboard")
        let kit = try store.kit(["name":"Проверка","files":[t]])
        store.clips = []
        try store.prune()
        try store.save()
        let saved = try Store(store.root)
        let rows = saved.kits.first?["files"] as? [Row] ?? []
        let files = try saved.checked(rows)
        guard kit["id"] as? String == saved.kits.first?["id"] as? String,
              try String(contentsOf:url(files[0]),encoding:.utf8) == "Полка",
              !fm.fileExists(atPath:url(t).path) else {throw fail("Template persistence")}
        if (try? store.checked([])) != nil {throw fail("Empty selection")}
        try store.add([try store.snapshot(Data("Проверка".utf8),text:"Проверка")])
    }
    func webView(_ view:WKWebView,didFinish navigation:WKNavigation!) {
        loaded = true
        if testing {
            do {try checkTransition()} catch {print(error);exit(1)}
            DispatchQueue.main.asyncAfter(deadline:.now()+3) {
                self.web.evaluateJavaScript("JSON.stringify([document.documentElement.dataset.design,document.querySelectorAll('#clips .card').length,typeof loadTemplates,document.getElementById('status').textContent])"){v,e in
                    let result = v as? String ?? ""
                    print("WebKit:",result,e as Any)
                    guard result.hasPrefix("[\"glass\",1,\"function\""), result.contains("⌘V") else {exit(1)}
                    self.web.evaluateJavaScript("el('templates-toggle').click()")
                    DispatchQueue.main.asyncAfter(deadline:.now()+1){
                        self.web.evaluateJavaScript("templates.length === 1 && !el('templates-workspace').hidden && drawerOffset===0 && getComputedStyle(document.documentElement).getPropertyValue('--mac-surface').trim().length>0"){ok,_ in
                            try? fm.removeItem(at:self.store.root)
                            if ok as? Bool == true {print("PASS: storage, WebKit, glass, clipboard card, templates");exit(0)}
                            exit(1)
                        }
                    }
                }
            }
        } else if !CommandLine.arguments.contains("--tray") {remember();showPanel()}
    }
    func webView(_ view:WKWebView,decidePolicyFor action:WKNavigationAction,decisionHandler:@escaping(WKNavigationActionPolicy)->Void) {
        let ok = action.request.url?.standardizedFileURL == Bundle.main.resourceURL?.appendingPathComponent("ui/panel.html").standardizedFileURL
        decisionHandler(ok ? .allow : .cancel)
    }
    func resize()->CGFloat {
        let area = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame.insetBy(dx:12,dy:12)
        let place = layout["placement"] as? String ?? "center"
        let side = place != "center"
        let w:CGFloat = side ? 440:1120, h:CGFloat = side ? 840:560
        let z = min(CGFloat((layout["scale"] as? NSNumber)?.doubleValue ?? 1),area.width/w,area.height/h)
        let width = w*z,height = (h-(side ? 0:edge*260))*z
        let x = side ? (place=="left" ? area.minX:area.maxX-width) : area.midX-width/2
        let glass = (layout["design"] as? String ?? "glass") == "glass"
        effect.state = glass ? .active:.inactive
        effect.appearance = NSAppearance(named:layout["theme"] as? String == "light" ? .aqua:.darkAqua)
        effect.layer?.cornerRadius = (glass ? 22:8)*z
        panel.setFrame(NSRect(x:x,y:side ? area.midY-height/2:area.minY,width:width,height:height),display:true)
        web.frame = NSRect(x:0,y:0,width:width,height:h*z)
        return z
    }
    func post(_ m:Row) {
        guard loaded || m["ticket"] != nil else {return}
        web.callAsyncJavaScript("window.polkaReceive(payload)",arguments:["payload":m],in:nil,in:.page,completionHandler:nil)
    }
    func dismiss(){
        waitingForPaste = false
        waitingForDownloads = false
        panel.orderOut(nil)
        post(["winterVisible":false])
    }
    @objc func quit(){NSApp.terminate(nil)}
    @objc func toggle(){
        guard loaded else {return}
        if panel.isVisible && panel.isKeyWindow {dismiss();return}
        remember()
        showPanel()
    }
    func showPanel(){
        guard loaded else {return}
        panel.level = .floating
        _ = resize()
        NSApp.activate(ignoringOtherApps:true)
        panel.makeKeyAndOrderFront(nil)
        panel.orderFrontRegardless()
        panel.makeFirstResponder(web)
        post(["open":true,"enter":true,"winterVisible":true])
        if !warning.isEmpty {post(["errorText":warning]);warning = ""}
    }
    func remember(){
        if let app = NSWorkspace.shared.frontmostApplication, app.bundleIdentifier != "com.apple.systempreferences", app.processIdentifier != ProcessInfo.processInfo.processIdentifier {target = app}
    }
    func bindings() throws {
        keys.reset()
        try keys.register(settings["shortcut"] as? Row ?? ["code":"KeyV","alt":true],0)
        for (i,k) in store.kits.enumerated(){
            if let s = k["shortcut"] as? Row {try keys.register(s,i+1)}
        }
    }
    func hot(_ id:Int){
        if id==0 {toggle();return}
        guard store.kits.indices.contains(id-1) else {return}
        remember()
        do {try transfer(store.kits[id-1]["files"] as? [Row] ?? [],drag:false)}
        catch {warning = error.localizedDescription;if !panel.isVisible {toggle()} else {post(["errorText":warning])}}
    }
    func poll(){
        checkAccess()
        do {
            if now-lastClean > 60000 {lastClean = now;try store.prune()}
            guard historyEnabled else {return}
            let n = board.changeCount
            guard seq != n else {return}
            seq = n
            let types = board.types ?? []
            if types.contains(where:{["org.nspasteboard.ConcealedType","org.nspasteboard.TransientType","org.nspasteboard.AutoGeneratedType"].contains($0.rawValue)}) {return}
            var rows:[Row] = []
            if let files = board.readObjects(forClasses:[NSURL.self],options:[.urlReadingFileURLsOnly:true]) as? [URL], !files.isEmpty {
                rows = files.prefix(300).compactMap{try? store.item($0)}
            } else if let png = board.data(forType:.png) ?? board.data(forType:.tiff).flatMap({NSBitmapImageRep(data:$0)?.representation(using:.png,properties:[:])}) {
                rows = [try store.snapshot(png)]
            } else if let text = board.string(forType:.string),!text.isEmpty {
                rows = [try store.snapshot(Data(text.utf8),text:text)]
            }
            if !rows.isEmpty && board.changeCount==n {try store.add(rows);post(["refresh":true])}
        } catch {post(["errorText":error.localizedDescription])}
    }
    func draggingSession(_ session:NSDraggingSession,sourceOperationMaskFor context:NSDraggingContext)->NSDragOperation {.copy}
    func transfer(_ input:[Row],drag:Bool) throws {
        let rows = try store.checked(input)
        let files = rows.map(url)
        if drag {
            guard let e = dragEvent, NSEvent.pressedMouseButtons & 1 == 1 else {throw fail("Повторите перетаскивание")}
            let items = files.map{u -> NSDraggingItem in
                let it = NSDraggingItem(pasteboardWriter:u as NSURL)
                let p = web.convert(e.locationInWindow,from:nil)
                it.setDraggingFrame(NSRect(origin:p,size:NSSize(width:36,height:36)),contents:NSWorkspace.shared.icon(forFile:u.path))
                return it
            }
            web.beginDraggingSession(with:items,event:e,source:self)
            return
        }
        let texts = rows.filter{$0["contentKind"] as? String == "text"}
        var values:[NSPasteboardWriting] = files.map{$0 as NSURL}
        if texts.count==rows.count {
            values = [try files.map{try String(contentsOf:$0,encoding:.utf8)}.joined(separator:"\n") as NSString]
        } else if rows.count==1,rows[0]["contentKind"] as? String == "image",let img = NSImage(contentsOf:files[0]) {values = [img]}
        board.clearContents()
        guard board.writeObjects(values) else {throw fail("Не удалось записать буфер")}
        seq = board.changeCount
        let change = seq
        dismiss()
        let route = pasteRoute(granted:autoEnabled && CGPreflightPostEventAccess())
        if route == .request {
            DispatchQueue.main.async { [weak self] in
                guard let self, self.board.changeCount == change else {return}
                self.requestPasteAccess()
            }
            return
        }
        target?.activate(options:[])
        guard let app = target, !app.isTerminated, route == .automatic else {
            manualHint()
            return
        }
        DispatchQueue.main.asyncAfter(deadline:.now()+0.28){
            guard self.board.changeCount==change else {return}
            guard app.isActive, self.autoEnabled, CGPreflightPostEventAccess() else {self.manualHint();return}
            for pressed in [true,false] {
                let event = CGEvent(keyboardEventSource:nil,virtualKey:9,keyDown:pressed)
                event?.flags = .maskCommand
                event?.postToPid(app.processIdentifier)
            }
        }
    }
}


let app = NSApplication.shared
let delegate = Polka()
app.setActivationPolicy(.accessory)
app.delegate = delegate
app.run()
