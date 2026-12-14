import Foundation

typealias Row = [String:Any]
let fm = FileManager.default
var now: Double { Date().timeIntervalSince1970 * 1000 }
func fail(_ s:String) -> NSError {
    NSError(domain:"Polka",code:1,userInfo:[NSLocalizedDescriptionKey:s])
}
func url(_ row:Row) -> URL { URL(fileURLWithPath:row["path"] as? String ?? "/") }
func stamp(_ row:Row) -> Double { (row["stamp"] as? NSNumber)?.doubleValue ?? 0 }

final class Store {
    let root:URL
    var state:Row = [:]
    var allowed = Set<String>()
    var cache:URL { root.appendingPathComponent("History") }
    var index:URL { root.appendingPathComponent("state.json") }
    var clips:[Row] {
        get { state["clips"] as? [Row] ?? [] }
        set { state["clips"] = newValue }
    }
    var kits:[Row] {
        get { state["kits"] as? [Row] ?? [] }
        set { state["kits"] = newValue }
    }
    var privacy:Row { state["privacy"] as? Row ?? ["retentionMs":86400000] }
    var since:Double { now - ((privacy["retentionMs"] as? NSNumber)?.doubleValue ?? 86400000) }
    init(_ dir:URL) throws {
        root = dir
        try fm.createDirectory(at:cache,withIntermediateDirectories:true,attributes:[.posixPermissions:0o700])
        if fm.fileExists(atPath:index.path) {
            guard let saved = try JSONSerialization.jsonObject(with:Data(contentsOf:index)) as? Row else {throw fail("Повреждены настройки")}
            state = saved
        }
        try prune()
    }
    func save() throws {
        try JSONSerialization.data(withJSONObject:state).write(to:index,options:.atomic)
    }
    func item(_ u:URL, kind:String = "file", preview:String? = nil, download:Bool = false) throws -> Row {
        let v = try u.resourceValues(forKeys:[.isRegularFileKey,.fileSizeKey,.creationDateKey,.isSymbolicLinkKey])
        guard v.isRegularFile == true, v.isSymbolicLink != true, fm.isReadableFile(atPath:u.path) else { throw fail("Файл недоступен: "+u.lastPathComponent) }
        allowed.insert(u.path)
        let date = download ? (v.creationDate?.timeIntervalSince1970 ?? 0)*1000 : now
        return ["path":u.path,"name":preview ?? u.lastPathComponent,"key":(download ? "d:" : "c:")+u.path,"stamp":date,"kind":kind,"contentKind":kind,"size":v.fileSize ?? 0,"preview":preview ?? ""]
    }
    func snapshot(_ data:Data,text:String? = nil) throws -> Row {
        guard data.count <= 256*1024*1024 else {throw fail("Больше 256 МБ")}
        let u = cache.appendingPathComponent(UUID().uuidString+(text == nil ? ".png" : ".txt"))
        try data.write(to:u,options:.atomic)
        return try item(u,kind:text == nil ? "image" : "text",preview:text.map{String($0.prefix(140))})
    }
    func prune() throws {
        let before = clips
        clips = Array(before.filter{stamp($0) >= since}.prefix(300))
        let paths = Set(clips.map{url($0).lastPathComponent})
        for u in try fm.contentsOfDirectory(at:cache,includingPropertiesForKeys:nil) where !paths.contains(u.lastPathComponent) && UUID(uuidString:u.deletingPathExtension().lastPathComponent) != nil {
            try? fm.removeItem(at:u)
        }
        if before.count != clips.count {try save()}
    }
    func add(_ rows:[Row]) throws {
        var seen = Set<String>()
        clips = (rows+clips).filter{seen.insert(url($0).path).inserted}
        try prune()
        try save()
    }
    func downloads() throws -> [Row] {
        let dir = try fm.url(for:.downloadsDirectory,in:.userDomainMask,appropriateFor:nil,create:false)
        let cutoff = max(since,(state["cutoff"] as? NSNumber)?.doubleValue ?? 0)
        let hidden = Set(state["hidden"] as? [String] ?? [])
        let urls = try fm.contentsOfDirectory(at:dir,includingPropertiesForKeys:[.creationDateKey,.isRegularFileKey],options:.skipsHiddenFiles)
        var result:[Row] = []
        for u in urls where !hidden.contains("d:"+u.path) && !["download","part","crdownload","tmp"].contains(u.pathExtension) {
            guard let date = try? u.resourceValues(forKeys:[.creationDateKey]).creationDate, date.timeIntervalSince1970*1000 >= cutoff else {continue}
            if let row = try? item(u,download:true) {result.append(row)}
        }
        return Array(result.sorted{stamp($0)>stamp($1)}.prefix(300))
    }
    func checked(_ input:[Row]) throws -> [Row] {
        guard (1...100).contains(input.count) else {throw fail("Выберите от 1 до 100 файлов")}
        let saved = clips + kits.flatMap{$0["files"] as? [Row] ?? []}
        var total = 0
        for row in input {
            let u = url(row)
            guard allowed.contains(u.path) || saved.contains(where:{url($0)==u}) else {throw fail("Выберите файл заново")}
            let meta = try item(u)
            total += meta["size"] as? Int ?? 0
            if total > 256*1024*1024 {throw fail("Комплект больше 256 МБ")}
        }
        return input
    }
    func kit(_ m:Row) throws -> Row {
        let name = (m["name"] as? String ?? "").trimmingCharacters(in:.whitespacesAndNewlines)
        guard !name.isEmpty, name.count <= 80 else {throw fail("Введите название шаблона")}
        let files = try checked(m["files"] as? [Row] ?? [])
        let id = (m["id"] as? String).flatMap{UUID(uuidString:$0)}?.uuidString ?? UUID().uuidString
        let dir = root.appendingPathComponent("Templates").appendingPathComponent(UUID().uuidString)
        let old = kits
        var copies:[Row] = []
        do {
            for (i,file) in files.enumerated() {
                let folder = dir.appendingPathComponent(String(i))
                try fm.createDirectory(at:folder,withIntermediateDirectories:true)
                let dest = folder.appendingPathComponent(url(file).lastPathComponent)
                try fm.copyItem(at:url(file),to:dest)
                var row = file
                row["path"] = dest.path
                row["kind"] = "template"
                row["templateId"] = id
                row["index"] = i
                copies.append(row)
            }
            var row:Row = ["id":id,"name":name,"files":copies]
            row["shortcut"] = m["shortcut"]
            kits = [row]+old.filter{$0["id"] as? String != id}
            try save()
            return row
        } catch {kits = old;try? fm.removeItem(at:dir);throw error}
    }
}


