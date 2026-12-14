import SwiftUI
import AppKit

struct Welcome: View {
    @ObservedObject var model: AccessModel
    let start: () -> Void
    let proceed: () -> Void
    let close: () -> Void

    private let blue = Color(red:0.51,green:0.72,blue:1)
    private let tint = Color(red:0.20,green:0.45,blue:0.94)
    private var waiting:Bool {model.waiting && !model.trusted}
    var body: some View {
        VStack(alignment:.leading,spacing:0) {
            HStack(spacing:10) {
                Image(systemName:"tray.full.fill").font(.system(size:19))
                    .frame(width:36,height:36).background(tint,in:RoundedRectangle(cornerRadius:11))
                Text("Полка файлов").font(.system(size:16,weight:.semibold))
                Spacer()
                Text("⌥ V").font(.system(size:14,weight:.medium))
                    .padding(.horizontal,10).padding(.vertical,5)
                    .background(.white.opacity(0.09),in:RoundedRectangle(cornerRadius:7))
            }
            Text(waiting ? "Включите Polka на Mac" : "Настроим Полку")
                .font(.system(size:29,weight:.bold)).padding(.top,22)
            Text(waiting ? "В разделе «Универсальный доступ» включите Polka. Если её нет в списке, нажмите «+» и выберите Polka.app в «Программах»." : "Выберите, что вам нужно. Разрешения можно изменить позже через значок Полки в строке меню.")
                .font(.system(size:14)).foregroundStyle(.white.opacity(0.8))
                .lineSpacing(3).fixedSize(horizontal:false,vertical:true).padding(.top,7)
            VStack(spacing:0) {
                entry("doc.on.clipboard","История буфера","Сохраняет новые копии на этом Mac. Без доступа не будет истории.",$model.history)
                Divider().padding(.leading,58)
                entry("command","Автоматическая вставка",model.trusted ? "Универсальный доступ разрешён. Полка может нажимать ⌘V за вас." : "Для нажатия ⌘V нужен универсальный доступ. Без него вставляйте вручную.",$model.automatic)
                Divider().padding(.leading,58)
                entry("arrow.down.to.line","Загрузки","Показывает недавние файлы. Без доступа эта колонка останется пустой.",$model.downloads)
            }.background(.white.opacity(0.055),in:RoundedRectangle(cornerRadius:16))
             .overlay(RoundedRectangle(cornerRadius:16).stroke(.white.opacity(0.1))).padding(.top,20)
            Spacer(minLength:12)
            Text(waiting ? "Системные настройки → Конфиденциальность и безопасность → Универсальный доступ" : "Mac запросит только нужные разрешения. Подтвердите их в системных окнах.")
                .font(.system(size:13)).foregroundStyle(blue).fixedSize(horizontal:false,vertical:true)
            Spacer(minLength:12)
            HStack(spacing:14) {
                Button(action:close){Text("Выйти").foregroundStyle(.white.opacity(0.75))}
                Spacer()
                if waiting {
                    Button(action:proceed){Text("Вставлять вручную").foregroundStyle(blue)}
                }
                Button(action:start) {
                    Text(waiting ? "Открыть настройки" : "Продолжить")
                        .font(.system(size:14,weight:.semibold)).padding(.horizontal,22).frame(height:40)
                        .background(tint,in:RoundedRectangle(cornerRadius:11))
                }.keyboardShortcut(.defaultAction)
            }.buttonStyle(.plain)
        }
        .padding(28).frame(width:536,height:570,alignment:.topLeading)
        .foregroundStyle(.white)
        .background(LinearGradient(colors:[Color(red:0.17,green:0.22,blue:0.32),Color(red:0.11,green:0.12,blue:0.15)],startPoint:.topLeading,endPoint:.center))
        .clipShape(RoundedRectangle(cornerRadius:23))
        .overlay(RoundedRectangle(cornerRadius:23).strokeBorder(.white.opacity(0.15)))
        .environment(\.colorScheme,.dark)
    }
    private func entry(_ symbol:String,_ title:String,_ note:String,_ value:Binding<Bool>) -> some View {
        HStack(spacing:12) {
            Image(systemName:symbol).font(.system(size:18,weight:.medium))
                .foregroundStyle(blue).frame(width:32,height:32)
                .background(blue.opacity(0.11),in:RoundedRectangle(cornerRadius:9))
            VStack(alignment:.leading,spacing:4){
                Text(title).font(.system(size:15,weight:.semibold))
                Text(note).font(.system(size:13)).foregroundStyle(.white.opacity(0.78))
                    .fixedSize(horizontal:false,vertical:true)
            }
            Spacer(minLength:3)
            Toggle(title,isOn:value).labelsHidden().toggleStyle(.switch).tint(tint)
        }.padding(.horizontal,15).frame(height:82)
    }
}

final class AccessModel:ObservableObject {
    @Published var automatic = true
    @Published var downloads = true
    @Published var history = true
    @Published var trusted = false
    @Published var waiting = false
}
