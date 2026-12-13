using System.Buffers.Binary;
namespace AttachBox;

// Packed DIB/DIBV5 from native applications has no BMP file header. Validate
// its layout before constructing a bounded BMP stream for the image decoder.
public static class ClipboardBitmap
{
 public static byte[] ToBmp(byte[] dib)
 {
  if(dib.Length<40||dib.Length>256*1024*1024)throw new InvalidOperationException("Некорректный размер изображения буфера.");
  var span=dib.AsSpan();uint header=BinaryPrimitives.ReadUInt32LittleEndian(span);
  if(!new uint[]{40,52,56,108,124}.Contains(header)||header>dib.Length)throw new InvalidOperationException("Неизвестный заголовок изображения буфера.");
  int width=BinaryPrimitives.ReadInt32LittleEndian(span[4..]),height=BinaryPrimitives.ReadInt32LittleEndian(span[8..]);
  ushort planes=BinaryPrimitives.ReadUInt16LittleEndian(span[12..]),bits=BinaryPrimitives.ReadUInt16LittleEndian(span[14..]);
  uint compression=BinaryPrimitives.ReadUInt32LittleEndian(span[16..]),colors=BinaryPrimitives.ReadUInt32LittleEndian(span[32..]);
  if(width<=0||height==0||height==int.MinValue||planes!=1||!new ushort[]{1,4,8,16,24,32}.Contains(bits)||(long)width*Math.Abs((long)height)>40000000)throw new InvalidOperationException("Недопустимые параметры изображения буфера.");
  if(compression!=0&&compression!=3&&compression!=6||compression!=0&&bits!=16&&bits!=32)throw new InvalidOperationException("Неподдерживаемое сжатие изображения буфера.");
  if(colors==0&&bits<=8)colors=1u<<bits;
  if(colors>256||bits<=8&&colors>(1u<<bits))throw new InvalidOperationException("Некорректная палитра изображения буфера.");
  long offset=header+(header==40&&compression!=0?(compression==6?16:12):0)+4L*colors;
  long pixelBytes=(((long)width*bits+31)/32)*4*Math.Abs((long)height);
  if(offset>dib.Length||pixelBytes>dib.Length-offset)throw new InvalidOperationException("Изображение буфера обрезано.");
  var bmp=new byte[checked(dib.Length+14)];bmp[0]=(byte)'B';bmp[1]=(byte)'M';
  BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(2),(uint)bmp.Length);
  BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(10),(uint)(offset+14));
  dib.CopyTo(bmp,14);return bmp;
 }
}
