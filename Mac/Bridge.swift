import Cocoa
import WebKit
import ServiceManagement

extension Polka {
    func userContentController(_ c:WKUserContentController,didReceive msg:WKScriptMessage){
        guard msg.frameInfo.isMainFrame,let m = msg.body as? Row else {return}
        if let n = m["drawer"] as? NSNumber {edge = min(1,max(0,CGFloat(n.doubleValue)));_ = resize();return}
        guard let ticket = m["ticket"] as? Int else {return}
        let old = store.state
        do {
            let value = try dispatch(m)
            post(["ticket":ticket,"value":value])
        } catch {
            store.state = old
            if !testing {try? bindings()}
            post(["ticket":ticket,"error":error.localizedDescription])
        }
    }
    func dispatch(_ m:Row) throws -> Any {
        let op = m["op"] as? String ?? ""
        switch op {
        case "list":
            try store.prune()
            var downloads:[Row] = []
            if !testing && downloadsEnabled && panel.isVisible {
                if !downloadsChecked {probeDownloads()}
                else if !downloadsDenied {
                    do {downloads = try store.downloads()}
                    catch {downloadsDenied = true}
                }
            }
            let needsPaste = !testing && autoEnabled && requestedPaste && !CGPreflightPostEventAccess()
            return ["pasteBlocked":needsPaste,"ready":true,"clips":store.clips,"downloads":downloads,"privacy":store.privacy,
                    "clipboardError":warning,"manual":!autoEnabled,"folderDenied":downloadsEnabled && downloadsDenied,
                    "folderOff":!downloadsEnabled,"historyOff":!historyEnabled] as Row
        case "paste-info":
            if !testing {DispatchQueue.main.async {self.pasteInfo()}}
            return true
        case "folder-settings":
            guard !testing, downloadsDenied, downloadsEnabled else {return false}
            let link = URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_FilesAndFolders")!
            if !NSWorkspace.shared.open(link) {throw fail("Откройте «Конфиденциальность и безопасность», затем «Файлы и папки»")}
            waitingForDownloads = true
            leavePanelAvailable()
            return true
        case "settings-get":return settings
        case "settings-save":
            store.state["settings"] = m["settings"]
            if !testing {try bindings()}
            try store.save()
            return settings
        case "layout":
            layout.merge(m){_,v in v}
            return ["scale":Double(resize())]
        case "shelf-layout-get":return store.state["split"] ?? ["ratio":0.5]
        case "shelf-layout-save":store.state["split"] = m["layout"]
        case "privacy-get":return store.privacy
        case "privacy-save":
            guard let patch = m["patch"] as? Row, let ms = patch["retentionMs"] as? Int, [900000,3600000,21600000,86400000].contains(ms) else {throw fail("Проверьте срок хранения")}
            store.state["privacy"] = patch
            try store.prune()
            try store.save()
            return store.privacy
        case "winter-get":return store.state["winter"] ?? true
        case "winter-set":
            store.state["winter"] = m["enabled"]
            try store.save()
            return store.state["winter"] ?? true
        case "startup-get":return SMAppService.mainApp.status == .enabled
        case "startup-set":
            if m["enabled"] as? Bool == true {try SMAppService.mainApp.register()}
            else {try SMAppService.mainApp.unregister()}
            if SMAppService.mainApp.status == .requiresApproval {throw fail("Подтвердите автозапуск в системных настройках")}
            return SMAppService.mainApp.status == .enabled
        case "template-list":return store.kits
        case "template-save","template-delete","template-restore":
            let previous = store.state
            do {
                var saved:Row?
                if op=="template-save" {saved = try store.kit(m)}
                else if op=="template-delete",let id = m["id"] as? String {
                    store.state["deleted"] = store.kits.first{$0["id"] as? String == id}
                    store.kits.removeAll{$0["id"] as? String == id}
                } else if let kit = store.state["deleted"] as? Row {
                    store.kits.insert(kit,at:0)
                    store.state.removeValue(forKey:"deleted")
                }
                if !testing {try bindings()}
                try store.save()
                if let saved = saved {return saved}
                return store.kits
            } catch {store.state = previous;try? store.save();throw error}
        case "clear":
            store.clips = []
            store.state["hidden"] = []
            store.state["cutoff"] = now
            try store.prune()
        case "remove":
            if let key = m["key"] as? String {
                if key.hasPrefix("d:") {store.state["hidden"] = Array(((store.state["hidden"] as? [String] ?? [])+[key]).suffix(600))}
                else {store.clips.removeAll{$0["key"] as? String == key};try store.prune()}
            }
        case "thumb":
            guard let p = m["path"] as? String else {throw fail("Нет пути")}
            _ = try store.checked([["path":p]])
            guard let source = CGImageSourceCreateWithURL(URL(fileURLWithPath:p) as CFURL,nil),
                  let image = CGImageSourceCreateThumbnailAtIndex(source,0,[kCGImageSourceCreateThumbnailFromImageAlways:true,kCGImageSourceThumbnailMaxPixelSize:200] as CFDictionary),
                  let data = NSBitmapImageRep(cgImage:image).representation(using:.png,properties:[:]) else {throw fail("Нет миниатюры")}
            return ["data":data.base64EncodedString()]
        case "close":dismiss();return true
        case "pick":
            let dialog = NSOpenPanel()
            dialog.allowsMultipleSelection = true
            guard dialog.runModal() == .OK else {return [Row]()}
            return try dialog.urls.map{try store.item($0)}
        case "paste","drag":try transfer(m["items"] as? [Row] ?? [],drag:op=="drag");return true
        default:throw fail("Неизвестная команда")
        }
        try store.save()
        return true
    }
}

