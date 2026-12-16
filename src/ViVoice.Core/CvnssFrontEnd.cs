using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ViVoice.Core;

// Read-only authorized local B27-G2P checkout, pinned to inspected immutable blobs.
// This adapts spelling for CIT's public *text* endpoint, not phoneme IDs or weights.
public sealed class CvnssFrontEnd
{
    public const string Revision="41c727e6f26df0cf50de259ace1e0553fe2646f5";
    private readonly Dictionary<string,(string Cqn,string Phone)> rows=new(StringComparer.Ordinal);
    private readonly Dictionary<string,Dictionary<string,string?>> choices=new(StringComparer.Ordinal);
    private static readonly Regex Tokens=new(@"\[[^\]\r\n]+\]|[a-zA-Z]+(?:\{[^{}\r\n]+\})?|[^\p{L}{}\[\]]+|.",RegexOptions.CultureInvariant|RegexOptions.Singleline);
    public CvnssFrontEnd(string authorizedCheckout)
    {
        string data=Path.Combine(authorizedCheckout,"data");
        var reg=Verify(Path.Combine(data,"registry-v1.tsv"),"be63298d641fb47828715535d490213f4a6dd4f0");
        var amb=Verify(Path.Combine(data,"ambiguity.jsonl"),"5f5343951adc1303fcbba0894917931da7600d8a");
        using(var sr=new StringReader(reg))
        {
            if(sr.ReadLine()!="code\tcqn\treencoded\tcodec_status\treading_status\tphone") throw new InvalidDataException("Registry schema mismatch.");
            string? line; while((line=sr.ReadLine())!=null) { if(line=="") continue; var s=line.Split('\t'); if(s.Length!=6) throw new InvalidDataException("Registry row invalid."); rows.Add(s[0],(s[1],s[5])); }
        }
        using(var sr=new StringReader(amb))
        {
            string? line; while((line=sr.ReadLine())!=null)
            {
                if(line=="") continue; using var doc=JsonDocument.Parse(line); var a=doc.RootElement;
                choices.Add(a[0].GetString()!,a[3].EnumerateObject().ToDictionary(x=>x.Name,x=>x.Value.ValueKind==JsonValueKind.String?x.Value.GetString():null,StringComparer.Ordinal));
            }
        }
    }
    private static string Verify(string path,string expected)
    {
        if(new FileInfo(path).Length>20*1024*1024) throw new InvalidDataException("Registry vượt giới hạn.");
        byte[] raw=File.ReadAllBytes(path);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        hash.AppendData(Encoding.ASCII.GetBytes($"blob {raw.Length}\0")); hash.AppendData(raw);
        if(!Convert.ToHexString(hash.GetHashAndReset()).Equals(expected,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Blob B27-G2P không khớp revision đã khóa. Không tự tải/cập nhật.");
        return new UTF8Encoding(false,true).GetString(raw);
    }
    public (string Original,string Cqn,string Phones) Resolve(string input)
    {
        var cqn=new StringBuilder(); var ph=new StringBuilder();
        foreach(Match m in Tokens.Matches(input))
        {
            string token=m.Value;
            if(token.StartsWith('[')&&token.EndsWith(']')) { cqn.Append(token); ph.Append(token); continue; }
            if(!char.IsLetter(token[0]))
            {
                if(token.Contains('{')||token.Contains('}')||token.Contains('[')||token.Contains(']')) throw new FormatException("Cú pháp CVSS lỗi.");
                cqn.Append(token); ph.Append(token); continue;
            }
            var parts=token.Split('{',2); string code=parts[0].ToLowerInvariant();
            if(!rows.TryGetValue(code,out var row)) throw new FormatException($"Mã '{parts[0]}' không có trong B27-G2P đã khóa; dùng chế độ Quốc ngữ.");
            string word=row.Cqn, phone=row.Phone;
            if(choices.TryGetValue(code,out var variants))
            {
                if(parts.Length!=2) throw new FormatException($"Mã '{code}' mơ hồ. Chọn rõ {code}{{{string.Join(" | ",variants.Keys)}}}.");
                word=parts[1][..^1];
                if(!variants.TryGetValue(word,out var p)||string.IsNullOrWhiteSpace(p)) throw new FormatException("Cách đọc thiếu hoặc chưa được xác nhận: "+word);
                phone=p;
            }
            else if(parts.Length!=1) throw new FormatException("Không có biến thể cho "+code);
            if(string.IsNullOrWhiteSpace(word)||string.IsNullOrWhiteSpace(phone)||phone=="-"||phone=="null") throw new FormatException($"Mã {code} thiếu âm vị.");
            if(char.IsUpper(parts[0][0])) word=char.ToUpperInvariant(word[0])+word[1..];
            cqn.Append(word); ph.Append(phone);
        }
        return(input,cqn.ToString(),ph.ToString());
    }
}
