import Cocoa

extension Polka {
    var downloadsEnabled:Bool { store.state["showDownloads"] as? Bool ?? true }
    var setupSeen:Bool { store.state["permissionsGuide"] as? Bool ?? false }

    func guide(trusted:Bool) -> NSAlert {
        let alert = NSAlert()
        alert.messageText = trusted ? "Автоматическая вставка доступна" : "Как вставлять из Полки?"
        let intro = trusted
          ? "Polka уже может нажимать ⌘V в выбранном приложении. Чтобы отозвать доступ, откройте настройки."
          : "Для автоматического нажатия ⌘V включите Polka в разделе «Конфиденциальность и безопасность» → «Универсальный доступ». Если её нет в списке, нажмите «+» и выберите Polka.app в «Программах».\n\nБез разрешения выберите карточку и нажмите ⌘V сами."
        alert.informativeText = intro + "\n\nПока Полка работает, она хранит историю копирования на этом Mac. Если система спросит о чтении буфера, оно нужно для истории. Открыть Полку можно через ⌥V или значок в строке меню."
        let choice = NSButton(checkboxWithTitle:"Показывать файлы из «Загрузок»",target:nil,action:nil)
        choice.state = downloadsEnabled ? .on : .off
        choice.sizeToFit()
        alert.accessoryView = choice
        alert.addButton(withTitle: trusted ? "Готово" : "Открыть настройки")
        alert.addButton(withTitle: trusted ? "Открыть настройки" : "Вставлять вручную")
        return alert
    }

    @objc func permissions() {
        if loaded {dismiss()}
        remember()
        NSApp.activate(ignoringOtherApps:true)
        let trusted = AXIsProcessTrusted()
        let dialog = guide(trusted:trusted)
        let response = dialog.runModal()
        store.state["permissionsGuide"] = true
        store.state["showDownloads"] = (dialog.accessoryView as? NSButton)?.state == .on
        do {try store.save()} catch {NSAlert(error:error).runModal()}
        let settingsRequested = trusted ? response == .alertSecondButtonReturn : response == .alertFirstButtonReturn
        if settingsRequested {
            openingSettings = true
            let link = URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!
            if !NSWorkspace.shared.open(link) {
                let key = kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String
                _ = AXIsProcessTrustedWithOptions([key:true] as CFDictionary)
            }
        } else if loaded {
            toggle()
        }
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

    func checkGuide() throws {
        guard !setupSeen, guide(trusted:false).buttons.last?.title == "Вставлять вручную",
              guide(trusted:true).buttons.first?.title == "Готово" else {throw fail("Permissions guide")}
        store.state["permissionsGuide"] = true
        store.state["showDownloads"] = false
        try store.save()
        let restored = try Store(store.root)
        guard restored.state["permissionsGuide"] as? Bool == true,
              restored.state["showDownloads"] as? Bool == false else {throw fail("Permissions not saved")}
        print("PASS: permission guide, manual fallback, preferences")
    }
}
