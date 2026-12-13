using AttachBox;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static class PasteChecks
{
 static void Check(bool value,string name){if(!value)throw new Exception(name);}
 static void Reject(Action action){try{action();}catch(InvalidOperationException){return;}catch(FormatException){return;}throw new Exception("Expected rejection");}
 public static void Run()
 {
  static byte[] Dib(int header,int width,int height,int bits,int compression,int colors,int extra){
   var d=new byte[header+extra+colors*4+(((Math.Abs(width)*bits+31)/32)*4*Math.Max(1,Math.Abs(height)))];
   void U32(int pos,int value)=>System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(pos),value);
   U32(0,header);U32(4,width);U32(8,height);d[12]=1;d[14]=(byte)bits;U32(16,compression);U32(32,colors);return d;
  }
  foreach(var dib in new[]{Dib(124,2,-1,32,3,0,0),Dib(40,2,1,32,3,0,12),Dib(40,2,1,24,0,0,0),Dib(40,2,1,8,0,2,0)}){
   var bmp=ClipboardBitmap.ToBmp(dib);Check(bmp[0]=='B'&&bmp[1]=='M',"BMP signature");Check(bmp.AsSpan(14).SequenceEqual(dib),"DIB bytes preserved");
   int offset=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(10));Check(offset<bmp.Length,"pixel offset");
  }
  Check(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(ClipboardBitmap.ToBmp(Dib(124,2,-1,32,3,0,0)).AsSpan(10))==138,"DIBV5 pixel offset");
  Check(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(ClipboardBitmap.ToBmp(Dib(40,2,1,32,3,0,12)).AsSpan(10))==66,"external bit masks");
  Reject(()=>ClipboardBitmap.ToBmp(new byte[12]));var truncated=Dib(124,2,1,32,3,0,0)[..125];Reject(()=>ClipboardBitmap.ToBmp(truncated));
  var invalid=Dib(40,1,1,24,0,0,0);System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(invalid.AsSpan(4),int.MaxValue);Reject(()=>ClipboardBitmap.ToBmp(invalid));
  Console.WriteLine("PASS: desktop DIBV5/top-down, DIB bitfields, RGB and palettes preserve bytes and offsets; truncated and excessive images reject safely");
  var json=JsonSerializer.Serialize(new {text="Привет <script>\nмир",files=new[]{new {mime="image/png",data="AP8BgA=="},new {mime="image/jpeg",data="/9j/"}}});
  var payload=PastePayload.Parse(json);Check(payload.Images.Count==2&&payload.Text.Contains("Привет"),"batch");Check(payload.Images[0].Bytes.SequenceEqual(new byte[]{0,255,1,128}),"binary");
  var html=payload.Html();var bytes=Encoding.UTF8.GetBytes(html);int Offset(string name)=>int.Parse(Regex.Match(html,name+@":(\d+)").Groups[1].Value);
  Check(Offset("EndHTML")==bytes.Length,"EndHTML byte offset");var fragment=Encoding.UTF8.GetString(bytes[Offset("StartFragment")..Offset("EndFragment")]);
  Check(fragment.Contains("&lt;script&gt;")&&fragment.Contains("<br>")&&fragment.Contains("Привет"),"escaped UTF8 fragment");Check(Regex.Matches(fragment,"<img ").Count==2,"all images");
  Console.WriteLine("PASS: native payload retains binary batches, Unicode captions and exact UTF-8 CF_HTML offsets");
  Reject(()=>PastePayload.Parse("{\"text\":\"\",\"files\":[]}"));Reject(()=>PastePayload.Parse("{\"files\":[{\"mime\":\"application/pdf\",\"data\":\"YQ==\"}]}"));Reject(()=>PastePayload.Parse("{\"files\":[{\"mime\":\"image/png\",\"data\":\"bad!\"}]}"));
  Reject(()=>PastePayload.Parse(JsonSerializer.Serialize(new {text=new string('x',PastePayload.Limit+1)})));
  Reject(()=>PastePayload.Parse(JsonSerializer.Serialize(new {files=Enumerable.Range(0,101).Select(_=>new {mime="image/png",data="YQ=="}).ToArray()})));
  Console.WriteLine("PASS: native validation rejects empty, unsupported, corrupt, oversized and excessive selections");
  var now=DateTime.UtcNow;var id=Guid.NewGuid().ToString();var other=Guid.NewGuid().ToString();var buffer=new PasteBuffer();
  buffer.Start(id,now);buffer.Append(id,json[..10],now);buffer.Append(id,json[10..],now);Check(buffer.Read(id,now).Text==payload.Text,"staging");
  Reject(()=>buffer.Start(other,now));Reject(()=>buffer.Append(other,"x",now));Reject(()=>buffer.Append(id,new string('x',393217),now));Reject(()=>buffer.Read(id,now.AddSeconds(46)));
  buffer.Start(other,now.AddSeconds(46));buffer.Clear();Reject(()=>buffer.Read(other,now.AddSeconds(46)));
  Console.WriteLine("PASS: native staging is session-bound, bounded, expires, rejects overlap and cancels cleanly");
  var guard=new ClipboardSequenceGuard();guard.Remember(100);guard.Remember(101);Check(guard.Contains(100)&&guard.Contains(101),"temporary and restored sequence");Check(!guard.Contains(102),"new user copy is not suppressed");Check(ClipboardSequenceGuard.MayRestore(100,100),"own clipboard may restore");Check(!ClipboardSequenceGuard.MayRestore(102,100),"new user copy must survive rollback");
  for(uint n=110;n<120;n++)guard.Remember(n);Check(!guard.Contains(100)&&guard.Contains(119),"sequence ledger bound");
  Console.WriteLine("PASS: internal and restored clipboard writes are excluded by exact sequence; genuine new copies are retained and never overwritten by rollback");
 }
}
