using System.Runtime.InteropServices;
using System.Diagnostics;

internal static class ClipboardDiagnostics
{
 [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
 public static void Run(){
  var version=System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);
  using var form=new Form{Text="Полка файлов "+version+" — проверка Telegram",Width=570,Height=245,StartPosition=FormStartPosition.CenterScreen};
  var label=new Label{Dock=DockStyle.Fill,Padding=new Padding(20),Text="Скопируйте фото в Telegram Desktop через «Копировать изображение».\n\nПроверка ждёт новое копирование до 45 секунд.\nСодержимое фото и текст в отчёт не записываются."};
  var open=new Button{Dock=DockStyle.Bottom,Height=38,Text="Открыть отчёт",Enabled=false};form.Controls.Add(label);form.Controls.Add(open);
  string report=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"Polka-Telegram-diagnostic.json");
  uint initial=GetClipboardSequenceNumber(),last=initial;bool finished=false;int attempts=0;var until=DateTime.UtcNow.AddSeconds(45);
  using var timer=new System.Windows.Forms.Timer{Interval=350};
  void Finish(string status){finished=true;timer.Stop();ClipboardTrace.Write(last,"diagnostic_finished",new {status});ClipboardTrace.Export(report);label.Text=status+"\n\nОтчёт на рабочем столе:\nPolka-Telegram-diagnostic.json\n\nЭто только технические сведения, без содержимого буфера.";open.Enabled=true;}
  open.Click+=(_,_)=>Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+report+"\""){UseShellExecute=true});
  timer.Tick+=(_,_)=>{
   if(DateTime.UtcNow>=until){Finish("За время проверки изображение не прочитано.");return;}
   uint seq=GetClipboardSequenceNumber();if(seq==initial)return;if(seq!=last){last=seq;attempts=0;}if(attempts++>=12)return;
   try{
    using var image=ClipboardImages.ReadNative(seq,out bool offered);
    if(image!=null){Finish("Изображение прочитано напрямую: "+image.Width+" × "+image.Height+".");return;}
    var data=Clipboard.GetDataObject();using var managed=data==null?null:ClipboardImages.ReadManaged(data);
    if(managed!=null){ClipboardTrace.Write(seq,"managed_image_decoded",new {width=managed.Width,height=managed.Height});Finish("Изображение прочитано через Windows: "+managed.Width+" × "+managed.Height+".");return;}
    ClipboardTrace.Write(seq,"image_not_read",new {offered,attempt=attempts});label.Text="Копирование обнаружено, проверяю форматы…\n\nЕсли скопировали текст, попробуйте именно «Копировать изображение» в Telegram.";
   }catch(Exception error){ClipboardTrace.Write(seq,"diagnostic_error",new {errorType=error.GetType().Name,hresult=error.HResult,attempt=attempts});}
  };
  form.FormClosing+=(_,_)=>{if(!finished){ClipboardTrace.Write(last,"diagnostic_closed");ClipboardTrace.Export(report);}};
  form.Shown+=(_,_)=>timer.Start();Application.Run(form);
 }
}
