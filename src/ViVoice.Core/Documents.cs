using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ViVoice.Core;
public static class Documents
{
    public static string Read(string path)
    {
        if(new FileInfo(path).Length > 16*1024*1024) throw new IOException("File quá 16 MiB; dùng CIT gốc hoặc chia tài liệu.");
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext is ".txt" or ".srt") return File.ReadAllText(path,new UTF8Encoding(false,true));
        if(ext!=".docx") throw new NotSupportedException("Dùng chức năng đọc PDF/.doc trong CIT gốc.");
        using var z=ZipFile.OpenRead(path);
        var entry=z.GetEntry("word/document.xml") ?? throw new InvalidDataException("DOCX thiếu document.xml.");
        if(entry.Length>16*1024*1024) throw new IOException("DOCX XML quá 16 MiB.");
        using var stream=entry.Open();
        using var xr=XmlReader.Create(stream,new XmlReaderSettings{ DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=16*1024*1024 });
        var doc=XDocument.Load(xr); XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        return string.Join("\n",doc.Descendants(w+"p").Select(p=>string.Concat(p.Descendants(w+"t").Select(t=>t.Value))));
    }
}
public static class Files
{
    public static string Save(Audio audio, string folder, string stem)
    {
        Directory.CreateDirectory(folder);
        var safe=string.Concat(stem.Select(c=>Path.GetInvalidFileNameChars().Contains(c)||char.IsControl(c)?'_':c)).Trim('.', ' ');
        if(string.IsNullOrWhiteSpace(safe)) safe="voice";
        if(safe.Length>80) safe=safe[..80];
        string baseName=Path.Combine(folder,$"{safe}-{Guid.NewGuid():N}");
        string path=baseName+"."+audio.Format;
        using(var f=new FileStream(path,FileMode.CreateNew)) f.Write(audio.Bytes);
        if(audio.Srt!=null) File.WriteAllText(baseName+".srt",audio.Srt,new UTF8Encoding(false));
        return path;
    }
}
