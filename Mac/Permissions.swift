import Cocoa

extension Polka {
    var downloadsEnabled:Bool { store.state["showDownloads"] as? Bool ?? true }
    var historyEnabled:Bool { store.state["historyEnabled"] as? Bool ?? true }
    var autoEnabled:Bool { store.state["autoPaste"] as? Bool ?? true }

    func addOptions(_ menu:NSMenu) {
        for (label,key,enabled) in [("История буфера","historyEnabled",historyEnabled),
                                    ("Загрузки","showDownloads",downloadsEnabled),
                                    ("Автоматическая вставка","autoPaste",autoEnabled)] {
            let item = menu.addItem(withTitle:label,action:#selector(changeOption(_:)),keyEquivalent:"")
            item.target = self
            item.representedObject = key
            item.state = enabled ? .on:.off
        }
        let item = menu.addItem(withTitle:"Настроить автовставку…",action:#selector(enablePaste),keyEquivalent:"")
        item.target = self
    }

    func setOption(_ key:String,_ enabled:Bool) {
        let old = store.state
        store.state[key] = enabled
        do {try store.save()} catch {store.state = old;NSAlert(error:error).runModal();return}
        status.menu?.items.first{($0.representedObject as? String) == key}?.state = enabled ? .on:.off
        if key == "historyEnabled" {seq = board.changeCount}
        if key == "autoPaste" && !enabled {waitingForPaste = false}
        if key == "showDownloads" {waitingForDownloads = false;downloadsDenied = false;downloadsChecked = false}
        if panel.isVisible {post(["refresh":true])}
    }

    @objc func changeOption(_ item:NSMenuItem) {
        guard let key = item.representedObject as? String else {return}
        if key == "autoPaste" && !autoEnabled {enablePaste();return}
        setOption(key,item.state != .on)
    }

    @objc func enablePaste() {
        setOption("autoPaste",true)
        if AXIsProcessTrusted() {waitingForPaste = false;showPanel()}
        else {openAccessibility()}
    }

    func openAccessibility() {
        waitingForPaste = true
        leavePanelAvailable()
        let link = URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!
        if !NSWorkspace.shared.open(link) {
            let key = kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String
            _ = AXIsProcessTrustedWithOptions([key:true] as CFDictionary)
        }
    }

    func offerPasteAccess() {
        NSApp.activate(ignoringOtherApps:true)
        let alert = NSAlert()
        alert.messageText = "Разрешить Полке вставлять за вас?"
        alert.informativeText = "Выбранное уже в буфере. В разделе «Универсальный доступ» включите Polka. Если её нет в списке, нажмите «+» и выберите Polka в «Программах». После проверки Полка откроется сама."
        alert.addButton(withTitle:"Открыть настройки")
        alert.addButton(withTitle:"Вставлять вручную ⌘V")
        if alert.runModal() == .alertFirstButtonReturn {
            if AXIsProcessTrusted() {waitingForPaste = false;showPanel()} else {openAccessibility()}
        } else {
            setOption("autoPaste",false)
            target?.activate(options:[])
            manualHint()
        }
    }

    func leavePanelAvailable() {
        panel.level = .normal
        if !panel.isVisible {
            panel.orderFront(nil)
            post(["open":true,"enter":true,"winterVisible":true])
        }
    }

    func checkAccess() {
        guard waitingForPaste || waitingForDownloads else {return}
        if waitingForPaste {acceptTrust(AXIsProcessTrusted())}
        if waitingForDownloads && downloadsDenied && downloadsEnabled && now-lastProbe > 1800 {probeDownloads()}
    }

    func acceptTrust(_ granted:Bool) {
        guard waitingForPaste && granted else {return}
        waitingForPaste = false
        if loaded {showPanel()}
    }

    func applicationDidBecomeActive(_ notification:Notification) {
        guard !testing && loaded else {return}
        panel.level = .floating
        checkAccess()
        if downloadsDenied && panel.isVisible {probeDownloads()}
    }

    func applicationShouldHandleReopen(_ sender:NSApplication,hasVisibleWindows flag:Bool) -> Bool {
        if loaded {remember();showPanel()}
        return true
    }

    func probeDownloads() {
        guard !testing, downloadsEnabled, !probingDownloads,
              let dir = fm.urls(for:.downloadsDirectory,in:.userDomainMask).first else {return}
        probingDownloads = true
        lastProbe = now
        DispatchQueue.global(qos:.userInitiated).async {
            let denied = (try? FileManager.default.contentsOfDirectory(at:dir,includingPropertiesForKeys:nil,options:.skipsHiddenFiles)) == nil
            DispatchQueue.main.async {
                self.probingDownloads = false
                guard self.downloadsEnabled else {return}
                let refresh = !self.downloadsChecked || denied != self.downloadsDenied
                self.downloadsChecked = true
                self.downloadsDenied = denied
                if !denied && self.waitingForDownloads {
                    self.waitingForDownloads = false
                    self.showPanel()
                    return
                }
                if refresh && self.panel.isVisible {self.post(["refresh":true])}
            }
        }
    }

    func checkTransition() throws {
        showPanel()
        guard panel.isVisible else {throw fail("First launch")}
        dismiss()
        waitingForPaste = true
        acceptTrust(false)
        guard waitingForPaste && !panel.isVisible else {throw fail("Premature access")}
        warning = "Shortcut busy"
        acceptTrust(true)
        guard !waitingForPaste && panel.isVisible else {throw fail("Access transition")}
        dismiss()
        acceptTrust(true)
        guard !panel.isVisible else {throw fail("Repeated access")}
        store.state["autoPaste"] = false
        showPanel()
        guard panel.isVisible && !autoEnabled else {throw fail("Manual mode")}
        print("PASS: direct launch, denied, granted with warning, no repeat, manual mode")
    }

    func manualHint(){
        guard let button = status?.button else {return}
        status.length = NSStatusItem.variableLength
        button.title = " ⌘V"
        button.toolTip = "Скопировано. Нажмите ⌘V для вставки."
        DispatchQueue.main.asyncAfter(deadline:.now()+4) { [weak self] in
            button.title = ""
            button.toolTip = "Полка файлов"
            self?.status.length = NSStatusItem.squareLength
        }
    }
}
