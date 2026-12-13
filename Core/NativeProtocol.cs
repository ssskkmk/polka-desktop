using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace AttachBox;
public sealed class NativeProtocol
{
 readonly Stream input=Console.OpenStandardInput(),output=Console.OpenStandardOutput();readonly object gate=new();
 public void Send(object message)
 {
  var bytes=JsonSerializer.SerializeToUtf8Bytes(message);if(bytes.Length>=1048576)throw new InvalidOperationException("Ответ слишком большой.");
  Span<byte> header=stackalloc byte[4];BinaryPrimitives.WriteInt32LittleEndian(header,bytes.Length);
  lock(gate){output.Write(header);output.Write(bytes);output.Flush();}
 }
 bool Read(byte[] data)
 {
  int offset=0;while(offset<data.Length){int n=input.Read(data,offset,data.Length-offset);if(n==0)return false;offset+=n;}return true;
 }
 public void Run(Bridge bridge,Func<string,object>? thumbnail=null,Func<JsonObject,object>? desktop=null)
 {
  var header=new byte[4];while(Read(header)){
   int length=BinaryPrimitives.ReadInt32LittleEndian(header);if(length<=0||length>1048576)return;
   var data=new byte[length];if(!Read(data))return;JsonObject? message;
   try{message=JsonNode.Parse(data) as JsonObject;}catch(JsonException){return;}if(message==null)return;
   var id=message["id"]?.DeepClone();
   try{var op=Bridge.Str(message,"op");var result=op.StartsWith("native-paste-",StringComparison.Ordinal)?desktop?.Invoke(message)??throw new InvalidOperationException("Обновите Windows-помощник через Install.cmd."):op=="history-update"&&desktop!=null?desktop(message):bridge.Handle(message,thumbnail);Send(new {id,result});}
   catch(Exception error){error=error.GetBaseException();Send(new {id,error=error is IOException||error is UnauthorizedAccessException?"Не удалось прочитать или сохранить файл. Проверьте доступ и свободное место.":error.Message});}
  }
 }
}
