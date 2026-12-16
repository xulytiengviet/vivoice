using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;

namespace ViVoice.Core;

public static class Wave
{
    public const int Rate = 48000;
    public const int BytesPerSecond = Rate * 2;
    public static byte[] Read(byte[] data)
    {
        if (data.Length < 44 || !data.AsSpan(0,4).SequenceEqual("RIFF"u8) || !data.AsSpan(8,4).SequenceEqual("WAVE"u8)) throw new InvalidDataException("Không phải WAV RIFF.");
        uint riffSize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4,4));
        if (riffSize != data.Length - 8) throw new InvalidDataException("RIFF chưa hoàn chỉnh.");
        bool fmt = false; byte[]? pcm = null;
        for (int i = 12; i + 8 <= data.Length;)
        {
            var id = data.AsSpan(i,4);
            uint n = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i+4,4));
            if (n > data.Length - i - 8) throw new InvalidDataException("WAV chunk lỗi.");
            var s = data.AsSpan(i+8, (int)n);
            if (id.SequenceEqual("fmt "u8))
            {
                if (n < 16 || BinaryPrimitives.ReadUInt16LittleEndian(s) != 1 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(s[2..]) != 1 ||
                    BinaryPrimitives.ReadUInt32LittleEndian(s[4..]) != Rate ||
                    BinaryPrimitives.ReadUInt32LittleEndian(s[8..]) != BytesPerSecond ||
                    BinaryPrimitives.ReadUInt16LittleEndian(s[12..]) != 2 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(s[14..]) != 16)
                    throw new InvalidDataException("Cần WAV PCM16 mono 48 kHz.");
                fmt = true;
            }
            else if (id.SequenceEqual("data"u8))
            {
                if (pcm != null || n == 0 || n % 2 != 0) throw new InvalidDataException("WAV PCM lỗi.");
                pcm = s.ToArray();
            }
            i = checked(i + 8 + (int)n + (int)(n % 2));
        }
        return fmt && pcm != null ? pcm : throw new InvalidDataException("WAV thiếu fmt/data.");
    }
    public static byte[] Encode(byte[] pcm)
    {
        if (pcm.Length == 0 || pcm.Length % 2 != 0) throw new ArgumentException("PCM16 rỗng hoặc lỗi.");
        using var fs = new MemoryStream(); using var w = new BinaryWriter(fs, Encoding.ASCII, true);
        void Tag(string t) => w.Write(Encoding.ASCII.GetBytes(t));
        Tag("RIFF"); w.Write(0); Tag("WAVE"); Tag("fmt "); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(Rate); w.Write(BytesPerSecond); w.Write((short)2); w.Write((short)16);
        Tag("data"); w.Write(pcm.Length); w.Write(pcm);
        byte[] label = Encoding.ASCII.GetBytes("AI-generated\0");
        Tag("LIST"); w.Write(4+8+label.Length+(label.Length%2)); Tag("INFO"); Tag("ICMT"); w.Write(label.Length); w.Write(label);
        if (label.Length % 2 != 0) w.Write((byte)0);
        fs.Position = 4; w.Write(checked((int)fs.Length-8)); w.Flush(); return fs.ToArray();
    }
}
public record Cue(TimeSpan Start, TimeSpan End, string Text);
public static class Timeline
{
    private static readonly Regex Stamp = new(@"^(\d{2,}):(\d{2}):(\d{2}),(\d{3})\s*-->\s*(\d{2,}):(\d{2}):(\d{2}),(\d{3})$", RegexOptions.CultureInvariant);
    public static Cue[] Parse(string srt)
    {
        var blocks = Regex.Split(srt.Replace("\r\n","\n").Replace('\r','\n').Trim(), @"\n\s*\n");
        var cues = new List<Cue>();
        foreach (string block in blocks)
        {
            var lines = block.Split('\n');
            if (lines.Length < 3 || !int.TryParse(lines[0].Trim().TrimStart('\uFEFF'), out _)) throw new FormatException("SRT cần chỉ số, mốc và lời.");
            var m = Stamp.Match(lines[1].Trim());
            if (!m.Success) throw new FormatException("Mốc SRT lỗi: " + lines[1]);
            TimeSpan At(int i) {
                int h=int.Parse(m.Groups[i].Value,CultureInfo.InvariantCulture), min=int.Parse(m.Groups[i+1].Value,CultureInfo.InvariantCulture), sec=int.Parse(m.Groups[i+2].Value,CultureInfo.InvariantCulture), ms=int.Parse(m.Groups[i+3].Value,CultureInfo.InvariantCulture);
                if (h>1 || min>=60 || sec>=60) throw new FormatException("Mốc ngoài giới hạn."); 
                return new TimeSpan(0,h,min,sec,ms);
            }
            var start=At(1); var end=At(5); string text=string.Join(" ",lines.Skip(2)).Trim();
            if (start>=end || end>TimeSpan.FromMinutes(20) || string.IsNullOrWhiteSpace(text) || (cues.Count>0 && start<cues[^1].End)) throw new FormatException("SRT rỗng, vượt 20 phút hoặc chồng lấn.");
            cues.Add(new(start,end,text));
            if (cues.Count>500) throw new FormatException("Tối đa 500 cue.");
        }
        return cues.ToArray();
    }
    // No silent truncation or implicit time stretching. Reject any overshoot.
    public static async Task<Audio> Dub(Cue[] cues, Func<string,CancellationToken,Task<Audio>> synth, CancellationToken ct)
    {
        if(cues.Length==0) throw new ArgumentException("Chưa có cue.");
        using var output=new MemoryStream();
        long end=0;
        foreach(var c in cues)
        {
            ct.ThrowIfCancellationRequested();
            long startBytes=(long)Math.Round(c.Start.TotalSeconds*Wave.Rate)*2;
            long endBytes=(long)Math.Round(c.End.TotalSeconds*Wave.Rate)*2;
            if(startBytes<end || endBytes<=startBytes || endBytes>20L*60*Wave.BytesPerSecond) throw new InvalidDataException("Timeline lỗi.");
            var audio=await synth(c.Text,ct);
            if(audio.Format!="wav") throw new InvalidDataException("Cần WAV.");
            byte[] pcm=Wave.Read(audio.Bytes);
            if(pcm.Length>endBytes-startBytes) throw new InvalidDataException($"Lượt tại {c.Start} dài quá khung; tăng tốc hoặc sửa lời, không cắt mất tiếng.");
            output.SetLength(startBytes); output.Position=startBytes; output.Write(pcm); end=endBytes;
        }
        output.SetLength(end);
        return new(Wave.Encode(output.ToArray()),"wav");
    }
}
