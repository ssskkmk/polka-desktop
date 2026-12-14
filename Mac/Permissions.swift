import Cocoa

enum PasteRoute {case automatic, request, manual}

extension Polka {
    func pasteRoute(granted:Bool) -> PasteRoute {
        if !autoEnabled {return .manual}
        if granted {return .automatic}
        return requestedPaste ? .manual : .request
    }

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
        let info = menu.addItem(withTitle:"Проверить доступ к вставке…",action:#selector(pasteInfo),keyEquivalent:"")
        info.target = self
    }

    @objc func pasteInfo() {
        let granted = CGPreflightPostEventAccess()
        let info = NSAlert()
        info.messageText = granted ? "Отправка ⌘V разрешена" : "macOS не разрешает отправить ⌘V"
        let path = Bundle.main.bundleURL.path
        let hint = granted ? (autoEnabled ? "Откройте нужную папку в Finder и вызовите Полку через ⌥V." : "В меню Полки включите «Автоматическая вставка».") : "Если Polka уже включена, проверьте, что разрешение выдано этой копии. При необходимости уберите старую запись Polka кнопкой «−», добавьте текущую через «+» и перезапустите Полку. Пока можно вставлять вручную через ⌘V."
        info.informativeText = hint + "\n\nЗапущена сборка 12\n" + path
        info.addButton(withTitle:"Закрыть")
        info.addButton(withTitle:"Показать в Finder")
        if !granted {info.addButton(withTitle:"Настройки")}
        NSApp.activate(ignoringOtherApps:true)
        switch info.runModal() {
        case .alertSecondButtonReturn: NSWorkspace.shared.activateFileViewerSelecting([Bundle.main.bundleURL])
        case .alertThirdButtonReturn: enablePaste()
        default: break
        }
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
        if CGPreflightPostEventAccess() {waitingForPaste = false;showPanel()}
        else {requestPasteAccess(openSettings:true)}
    }

    func requestPasteAccess(openSettings:Bool = false) {
        let first = !requestedPaste
        requestedPaste = true
        waitingForPaste = true
        leavePanelAvailable()
        post(["refresh":true])
        if first && !openSettings {
            // Let macOS register the running signed binary for keyboard events.
            let allowed = CGRequestPostEventAccess()
            if allowed || CGPreflightPostEventAccess() {acceptTrust(true)}
            return
        }
        let link = URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!
        if !NSWorkspace.shared.open(link) {
            post(["errorText":"В настройках конфиденциальности проверьте доступ Polka к управлению Mac."])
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
        if waitingForPaste {acceptTrust(CGPreflightPostEventAccess())}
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
        guard pasteRoute(granted:false) == .request else {throw fail("Missing initial request")}
        requestedPaste = true
        guard pasteRoute(granted:false) == .manual, pasteRoute(granted:true) == .automatic else {throw fail("Permission loop")}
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
        guard panel.isVisible && !autoEnabled && pasteRoute(granted:true) == .manual else {throw fail("Manual mode")}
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
