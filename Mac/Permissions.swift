import Cocoa
import SwiftUI

extension Polka {
    var downloadsEnabled:Bool { store.state["showDownloads"] as? Bool ?? true }
    var historyEnabled:Bool { store.state["historyEnabled"] as? Bool ?? true }
    var autoEnabled:Bool { store.state["autoPaste"] as? Bool ?? true }
    var setupSeen:Bool { store.state["welcomeV2"] as? Bool ?? false }

    func guideView() -> NSView {
        let v = Welcome(model:access,start:{[weak self] in self?.requestAccess()},
                        proceed:{[weak self] in self?.access.automatic = false; self?.finishSetup()},
                        close:{[weak self] in self?.quit()})
        return NSHostingView(rootView:v)
    }
    @objc func permissions() {
        if let w = guideWindow {NSApp.activate(ignoringOtherApps:true);w.makeKeyAndOrderFront(nil);return}
        if loaded {dismiss()}
        remember()
        access.automatic = autoEnabled
        access.downloads = downloadsEnabled
        access.history = historyEnabled
        access.trusted = AXIsProcessTrusted()
        access.waiting = false
        let w = Panel(contentRect:NSRect(x:0,y:0,width:536,height:570),styleMask:[.borderless],backing:.buffered,defer:false)
        guideWindow = w
        w.isReleasedWhenClosed = false
        w.title = "Разрешения Полки"
        w.backgroundColor = .clear
        w.isOpaque = false
        w.hasShadow = true
        w.hidesOnDeactivate = false
        w.isMovableByWindowBackground = true
        w.contentView = guideView()
        w.center()
        NSApp.activate(ignoringOtherApps:true)
        w.makeKeyAndOrderFront(nil)
    }

    func requestAccess() {
        guard guideWindow != nil, !configuring else {return}
        access.trusted = AXIsProcessTrusted()
        if access.automatic && !access.trusted {
            access.waiting = true
            let link = URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!
            if !NSWorkspace.shared.open(link) {
                let key = kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String
                _ = AXIsProcessTrustedWithOptions([key:true] as CFDictionary)
            }
            return
        }
        finishSetup()
    }

    func refreshAccess() {
        guard guideWindow != nil, access.waiting, !configuring, AXIsProcessTrusted() else {return}
        access.trusted = true
        access.waiting = false
        NSApp.activate(ignoringOtherApps:true)
        guideWindow?.makeKeyAndOrderFront(nil)
        finishSetup()
    }

    func finishSetup() {
        guard let w = guideWindow,!configuring else {return}
        configuring = true
        defer {configuring = false}
        let old = store.state
        store.state["welcomeV2"] = true
        store.state["historyEnabled"] = access.history
        store.state["showDownloads"] = access.downloads
        store.state["autoPaste"] = access.automatic
        do {try store.save()} catch {
            store.state = old
            NSAlert(error:error).runModal()
            return
        }
        if access.history {
            // Let macOS ask for access without saving anything copied before setup.
            _ = board.pasteboardItems?.count
            seq = board.changeCount
        }
        if access.downloads, let dir = fm.urls(for:.downloadsDirectory,in:.userDomainMask).first {
            do {_ = try fm.contentsOfDirectory(at:dir,includingPropertiesForKeys:nil,options:.skipsHiddenFiles)}
            catch {
                if let url = URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_FilesAndFolders") {
                    NSWorkspace.shared.open(url)
                }
                warning = "Разрешите Polka доступ к «Загрузкам» в разделе «Файлы и папки»."
            }
        }
        w.orderOut(nil)
        guideWindow = nil
        if loaded && warning.isEmpty {toggle()}
    }

    func checkGuide() throws {
        guard !setupSeen else {throw fail("Expected setup on first launch")}
        let preview = guideView()
        preview.frame = NSRect(x:0,y:0,width:536,height:570)
        preview.layoutSubtreeIfNeeded()
        guard preview.fittingSize.width <= 537,preview.fittingSize.height <= 571 else {throw fail("Guide layout")}
        if let output = ProcessInfo.processInfo.environment["POLKA_GUIDE_PREVIEW"],
           let rep = preview.bitmapImageRepForCachingDisplay(in:preview.bounds) {
            preview.cacheDisplay(in:preview.bounds,to:rep)
            try rep.representation(using:.png,properties:[:])?.write(to:URL(fileURLWithPath:output))
        }
        store.state["welcomeV2"] = true
        store.state["showDownloads"] = false
        store.state["autoPaste"] = false
        store.state["historyEnabled"] = false
        try store.save()
        let restored = try Store(store.root)
        guard restored.state["welcomeV2"] as? Bool == true,
              restored.state["showDownloads"] as? Bool == false,
              !historyEnabled, !autoEnabled else {throw fail("Setup persistence")}
        print("PASS: welcome view, opt-outs, preferences")
    }

    func manualHint(){
        guard let button = status?.button else {return}
        status.length = NSStatusItem.variableLength
        button.title = " ⌘V"
        button.toolTip = "Скопировано. Нажмите ⌘V для вставки. Настройте автоматическую вставку в меню «Разрешения»."
        DispatchQueue.main.asyncAfter(deadline:.now()+3) { [weak self] in
            button.title = ""
            button.toolTip = "Полка файлов"
            self?.status.length = NSStatusItem.squareLength
        }
    }


}
