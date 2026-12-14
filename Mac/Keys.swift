import Cocoa
import Carbon

final class Keys {
    var refs:[EventHotKeyRef] = []
    var callback:((Int)->Void)?
    var handler:EventHandlerRef?
    init() {
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(),{_,event,ptr in
            var id = EventHotKeyID(signature:0,id:0)
            guard let ptr = ptr, GetEventParameter(event,EventParamName(kEventParamDirectObject),EventParamType(typeEventHotKeyID),nil,MemoryLayout<EventHotKeyID>.size,nil,&id)==noErr else {return OSStatus(eventNotHandledErr)}
            Unmanaged<Keys>.fromOpaque(ptr).takeUnretainedValue().callback?(Int(id.id))
            return noErr
        },1,&spec,Unmanaged.passUnretained(self).toOpaque(),&handler)
    }
    func reset(){
        for r in refs {UnregisterEventHotKey(r)}
        refs.removeAll()
    }
    func register(_ s:Row,_ id:Int) throws {
        let letters = Array("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789")
        let codes:[UInt32] = [0,11,8,2,14,3,5,4,34,38,40,37,46,45,31,35,12,15,1,17,32,9,13,7,16,6,29,18,19,20,21,23,22,26,28,25]
        var map:[String:UInt32] = [:]
        for (i,c) in letters.enumerated(){map[(i<26 ? "Key":"Digit")+String(c)] = codes[i]}
        for (i,n) in [122,120,99,118,96,97,98,100,101,109,103,111].enumerated(){map["F\(i+1)"] = UInt32(n)}
        guard let key = map[s["code"] as? String ?? ""] else {throw fail("Неизвестная клавиша")}
        var mods:UInt32 = 0
        for (k,v) in [("ctrl",controlKey),("alt",optionKey),("shift",shiftKey),("meta",cmdKey)] where s[k] as? Bool == true {mods |= UInt32(v)}
        var ref:EventHotKeyRef?
        let token = EventHotKeyID(signature:0x504f4c4b,id:UInt32(id))
        guard mods != 0,RegisterEventHotKey(key,mods,token,GetApplicationEventTarget(),0,&ref)==noErr, let r = ref else {throw fail("Сочетание занято. Выберите другое.")}
        refs.append(r)
    }
}

