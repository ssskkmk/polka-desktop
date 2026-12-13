namespace AttachBox;
public static class ClipboardImageFormats
{
 // Original JPEG is explicitly supplied by Telegram Desktop in addition to
 // QImage. Registered formats must be read natively before OLE conversion.
 public static readonly string[] Encoded={"image/jpeg","image/jpg","JPEG","JFIF","PNG","image/png","image/x-png"};
}
