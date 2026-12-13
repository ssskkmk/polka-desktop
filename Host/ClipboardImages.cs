using AttachBox;
using System.Runtime.InteropServices;
using System.Text;

internal sealed class ClipboardImageReadException(string message):InvalidOperationException(message);

internal static class ClipboardImages
{
 [DllImport("user32.dll")]static extern bool OpenClipboard(IntPtr owner);
 [DllImport("user32.dll")]static extern bool CloseClipboard();
 [DllImport("user32.dll")]static extern IntPtr GetClipboardData(uint format);
 [DllImport("user32.dll")]static extern uint EnumClipboardFormats(uint previous);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClipboardFormatName(uint format,StringBuilder name,int length);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint RegisterClipboardFormat(string name);
 [DllImport("kernel32.dll")]static extern UIntPtr GlobalSize(IntPtr data);
 [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr data);
 [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr data);
 static Bitmap Copy(Image image){if((long)image.Width*image.Height>40000000)throw new InvalidOperationException("Разрешение изображения слишком велико.");return new Bitmap(image);}
 public static Image? ReadNative(uint sequence,out bool imageOffered){
  imageOffered=false;
  if(!OpenClipboard(IntPtr.Zero))throw new ExternalException("Буфер занят.");
  try{
   var formats=new List<object>();var available=new HashSet<uint>();uint current=0;int count=0;
   while((current=EnumClipboardFormats(current))!=0&&count++<128){available.Add(current);var name=new StringBuilder(256);GetClipboardFormatName(current,name,name.Capacity);formats.Add(new {id=current,name=name.ToString()});}
   ClipboardTrace.Write(sequence,"native_formats",formats);
   Exception? invalid=null;
   // Telegram PhotoMedia::setToClipboard explicitly publishes image/jpeg.
   // Read the original HGLOBAL bytes, without WinForms/OLE type conversion.
   foreach(string format in ClipboardImageFormats.Encoded){
    uint id=RegisterClipboardFormat(format);imageOffered|=available.Contains(id);var bytes=RawOpen(id);if(bytes==null)continue;
    try{using var stream=new MemoryStream(bytes);using var image=Image.FromStream(stream);var result=Copy(image);ClipboardTrace.Write(sequence,"image_decoded",new {format,bytes=bytes.Length,width=result.Width,height=result.Height});return result;}
    catch(Exception e)when(e is ArgumentException or InvalidOperationException or NotSupportedException){invalid=e;ClipboardTrace.Write(sequence,"format_decode_failed",new {format,errorType=e.GetType().Name});}
   }
   foreach(uint format in new uint[]{17,8}){
    imageOffered|=available.Contains(format);var bytes=RawOpen(format);if(bytes==null)continue;
    try{using var stream=new MemoryStream(ClipboardBitmap.ToBmp(bytes));using var image=Image.FromStream(stream);var result=Copy(image);ClipboardTrace.Write(sequence,"image_decoded",new {format,bytes=bytes.Length,width=result.Width,height=result.Height});return result;}
    catch(Exception e)when(e is ArgumentException or InvalidOperationException or NotSupportedException){invalid=e;ClipboardTrace.Write(sequence,"format_decode_failed",new {format,errorType=e.GetType().Name});}
   }
   imageOffered|=available.Contains(2)||invalid!=null;return null;
  }finally{CloseClipboard();}
 }
 // Last compatibility fallback for CF_BITMAP handles or managed data objects.
 public static Image? ReadManaged(IDataObject data){
  Exception? invalid=null;
  foreach(string format in ClipboardImageFormats.Encoded){
   if(!data.GetDataPresent(format,false))continue;
   try{
    var value=data.GetData(format,false);invalid=new InvalidOperationException("Изображение ещё не готово.");
    if(value is Stream stream){long position=stream.CanSeek?stream.Position:0;try{if(stream.CanSeek)stream.Position=0;using var image=Image.FromStream(stream);return Copy(image);}finally{if(stream.CanSeek)stream.Position=position;}}
    if(value is byte[] bytes){using var byteStream=new MemoryStream(bytes);using var image=Image.FromStream(byteStream);return Copy(image);}
   }catch(Exception e)when(e is ArgumentException or InvalidOperationException or NotSupportedException){invalid=e;}
  }
  if(data.GetDataPresent(DataFormats.Bitmap))try{if(data.GetData(DataFormats.Bitmap) is Image image){using(image)return Copy(image);}invalid=new InvalidOperationException("Изображение ещё не готово.");}
  catch(Exception e)when(e is ArgumentException or InvalidOperationException or NotSupportedException){invalid=e;}
  if(invalid!=null)throw new ClipboardImageReadException("Не удалось прочитать изображение. Диагностика: clipboard-latest.json.");return null;
 }
 static byte[]? RawOpen(uint format){
  var handle=GetClipboardData(format);if(handle==IntPtr.Zero)return null;
  ulong size=GlobalSize(handle).ToUInt64();if(size==0)return null;if(size>256UL*1024*1024)throw new InvalidOperationException("Изображение буфера слишком велико.");
  var memory=GlobalLock(handle);if(memory==IntPtr.Zero)throw new ExternalException("Изображение ещё не готово.");
  try{var bytes=new byte[(int)size];Marshal.Copy(memory,bytes,0,bytes.Length);return bytes;}finally{GlobalUnlock(handle);}
 }
}
