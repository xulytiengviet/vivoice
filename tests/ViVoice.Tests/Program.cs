using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ViVoice.Core;

static void Must(bool condition,string test){if(!condition)throw new Exception("FAIL: "+test);Console.WriteLine("PASS: "+test);}
static async Task Fails(Func<Task> action,string test){try{await action();}catch(InvalidOperationException){Console.WriteLine("PASS: "+test);return;}throw new Exception("FAIL: "+test);}
var pcm=new byte[9600];pcm[0]=17;var wav=Wave.Encode(pcm);
Must(Wave.Read(wav).SequenceEqual(pcm),"PCM16 48 kHz roundtrip");
Must(System.Text.Encoding.ASCII.GetString(wav).Contains("AI-generated"),"AI metadata");
var mock=new Mock(wav);
using var cit=new CitClient(mock);
Must((await cit.Voices(default)).Single().Id=="Hải Đăng","voices documented schema");
var audio=await cit.Generate("Xin chào","Hải Đăng","wav",1,true,true,default);
Must(audio.Format=="wav" && audio.Srt!.Contains("Xin chào"),"generate + SRT");
Must(mock.LastPost.Contains("Hải Đăng")||mock.LastPost.Contains("\\u"),"voice request");
var plain=await cit.Generate("Xin chào","Hải Đăng","mp3",1,false,true,default);
Must(plain.Format=="wav","MP3 fallback obeys content type");
var dialogue=await cit.Conversation(new[]{new Turn("MC","Xin chào","Hải Đăng")},"wav",1,.4,default);
Must(dialogue.Format=="wav"&&mock.LastPath=="api/tts/conversation","podcast API");
mock.Engine="ZeroTTS (int8)";
int count=mock.Posts;
await Fails(()=>cit.Generate("test","Hải Đăng","wav",1,false,true,default),"reject non-Turbo");
Must(mock.Posts==count,"no synthesis on forbidden model");
mock.Engine="VieNeu-TTS-v3-Turbo d3 (fp32)";
await Fails(()=>cit.Generate("test","Hải Đăng","wav",1,false,true,default),"reject d3");
mock.Engine="VieNeu-TTS-v3-Turbo (int8)";
mock.ChangeAfterPost=true;
await Fails(()=>cit.Generate("test","Hải Đăng","wav",1,false,true,default),"reject switched model");
mock.ChangeAfterPost=false;mock.Engine="VieNeu-TTS-v3-Turbo (int8)";
var cues=Timeline.Parse("1\n00:00:00,200 --> 00:00:00,500\nXin chào\n\n2\n00:00:00,800 --> 00:00:01,000\nChào");
var dub=await Timeline.Dub(cues,(_,_)=>Task.FromResult(new Audio(wav,"wav")),default);
var mixed=Wave.Read(dub.Bytes);Must(mixed.Length==96000&&mixed[19200]==17&&mixed[76800]==17&&mixed[0]==0,"SRT exact placement");
try{await Timeline.Dub(new[]{new Cue(TimeSpan.Zero,TimeSpan.FromMilliseconds(50),"a")},(_,_)=>Task.FromResult(new Audio(wav,"wav")),default);throw new Exception("FAIL overshoot");}catch(InvalidDataException){Console.WriteLine("PASS reject timeline overshoot");}
try{Timeline.Parse("1\n00:00:00,000 --> 00:00:00,500\na\n\n2\n00:00:00,200 --> 00:00:01,000\nb");throw new Exception("FAIL overlap");}catch(FormatException){Console.WriteLine("PASS reject overlap");}
string tmp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
try{Directory.CreateDirectory(tmp);var path=Files.Save(audio,tmp,"test");Must(File.Exists(path)&&File.Exists(Path.ChangeExtension(path,".srt")),"WAV/SRT saved");}
finally{Directory.Delete(tmp,true);}
Console.WriteLine("All mocked protocol/DSP tests passed. No real VieNeu inference was tested.");

sealed class Mock(byte[] wav):HttpMessageHandler
{
    public string Engine="VieNeu-TTS-v3-Turbo (int8)";
    public string LastPost="",LastPath="";public int Posts;public bool ChangeAfterPost;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
    {
        var path=req.RequestUri!.AbsolutePath.TrimStart('/');
        if(req.RequestUri.Host!="127.0.0.1")throw new Exception("Not loopback");
        if(path=="health")return new(HttpStatusCode.OK){Content=JsonContent.Create(new{status="ok",engine=Engine,sample_rate=48000,precision="int8",device="cpu",backend="onnx"})};
        if(path=="voices")return new(HttpStatusCode.OK){Content=JsonContent.Create(new[]{new{id="Hải Đăng",name="Hải Đăng",description="Nam",isCloned=false}})};
        Posts++;LastPath=path;LastPost=await req.Content!.ReadAsStringAsync(ct);
        if(ChangeAfterPost)Engine="ZeroTTS (int8)";
        if(path.EndsWith("generate-with-subtitles"))return new(HttpStatusCode.OK){Content=JsonContent.Create(new{audio_base64=Convert.ToBase64String(wav),format="wav",sample_rate=48000,srt="1\n00:00:00,000 --> 00:00:00,100\nXin chào\n"})};
        var content=new ByteArrayContent(wav);content.Headers.ContentType=new("audio/wav");return new(HttpStatusCode.OK){Content=content};
    }
}
