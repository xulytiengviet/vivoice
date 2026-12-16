using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ViVoice.Core;

public record Health(string Status, string Engine, [property: JsonPropertyName("sample_rate")] int SampleRate, string Precision, string Device, string Backend);
public record Voice(string Id, string Name, string? Gender, string? Region, string? Description, bool IsCloned)
{
    public override string ToString() => $"{Name} {(IsCloned ? "· giọng đã lưu" : "")} · {Description}";
}
public record Turn(string Speaker, string Text, [property: JsonPropertyName("voice_id")] string VoiceId);
public record Audio(byte[] Bytes, string Format, string? Srt = null);

// Only the documented public API; fixed loopback, no token, no auto download, proxy or redirects.
public sealed class CitClient : IDisposable
{
    public static readonly Uri Endpoint = new("http://127.0.0.1:8001/");
    private static readonly HashSet<string> Models = new(StringComparer.Ordinal)
    {
        "VieNeu-TTS-v3-Turbo (int8)", "VieNeu-TTS-v3-Turbo (fp32)", "VieNeu-TTS-v3-Turbo (GPU)",
        "VieNeu-TTS v3 Turbo (ONNX int8 CPU)"
    };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const int MaxPayload = 128 * 1024 * 1024;
    private readonly HttpClient http;
    private readonly SemaphoreSlim serial = new(1, 1);
    public CitClient(HttpMessageHandler? handler = null)
    {
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { BaseAddress = Endpoint, Timeout = Timeout.InfiniteTimeSpan };
    }
    public static void RequireTurbo(Health h)
    {
        if (h.Status != "ok" || !Models.Contains(h.Engine ?? "") || h.SampleRate != 48000)
            throw new InvalidOperationException($"Chỉ VieNeu-TTS v3 Turbo 48 kHz được phép. CIT báo: {h.Status} / {h.Engine}. Hãy chọn đúng model trong CIT và chờ sẵn sàng.");
    }
    private async Task<byte[]> ReadBounded(HttpResponseMessage r, CancellationToken ct)
    {
        if (!r.IsSuccessStatusCode)
            throw new HttpRequestException($"CIT HTTP {(int)r.StatusCode}; xem trạng thái và thao tác trên CIT.", null, r.StatusCode);
        if (r.Content.Headers.ContentLength > MaxPayload) throw new IOException("Phản hồi quá 128 MiB; hãy chia văn bản.");
        using var src = await r.Content.ReadAsStreamAsync(ct);
        using var dst = new MemoryStream();
        byte[] buffer = new byte[65536];
        int n;
        while ((n = await src.ReadAsync(buffer, ct)) != 0)
        {
            if (dst.Length + n > MaxPayload) throw new IOException("Phản hồi quá 128 MiB; hãy chia văn bản.");
            dst.Write(buffer, 0, n);
        }
        return dst.ToArray();
    }
    private async Task<T> Get<T>(string path, CancellationToken ct)
    {
        using var r = await http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, ct);
        var bytes = await ReadBounded(r, ct);
        return JsonSerializer.Deserialize<T>(bytes, Json) ?? throw new InvalidDataException("JSON CIT rỗng.");
    }
    public Task<Health> GetHealth(CancellationToken ct) => Get<Health>("health", ct);
    public async Task<Health> Check(CancellationToken ct)
    {
        var h = await GetHealth(ct);
        RequireTurbo(h);
        return h;
    }
    public async Task<Voice[]> Voices(CancellationToken ct)
    {
        await Check(ct);
        var voices = await Get<Voice[]>("voices", ct);
        return voices.Where(v => !string.IsNullOrWhiteSpace(v.Id)).ToArray();
    }
    private static void CheckText(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 20000) throw new ArgumentException("Nhập 1–20.000 ký tự; chia văn bản dài thành nhiều lượt.");
    }
    private static void CheckOptions(string format, double speed)
    {
        if (format is not ("wav" or "mp3") || !double.IsFinite(speed) || speed < .75 || speed > 1.5) throw new ArgumentException("Định dạng WAV/MP3; tốc độ 0,75–1,50.");
    }
    public Task<Audio> Generate(string text, string voiceId, string format, double speed, bool subtitles, bool dictionary, CancellationToken ct)
    {
        CheckText(text); CheckOptions(format, speed);
        return Send(subtitles ? "api/tts/generate-with-subtitles" : "api/tts/generate",
            new { text, voice_id = voiceId, format, speed, use_pronunciation_dict = dictionary }, subtitles, ct);
    }
    public Task<Audio> Conversation(IEnumerable<Turn> turns, string format, double speed, double pause, CancellationToken ct)
    {
        CheckOptions(format, speed);
        var ts = turns.ToArray();
        if (ts.Length < 1 || ts.Length > 200 || ts.Sum(t => (long)t.Text.Length) > 20000 || !double.IsFinite(pause) || pause < .05 || pause > 10) throw new ArgumentException("Hội thoại 1–200 lượt, tối đa 20.000 ký tự; nghỉ 0,05–10 giây.");
        foreach (var t in ts) { CheckText(t.Text); if (string.IsNullOrWhiteSpace(t.VoiceId)) throw new ArgumentException("Mỗi lượt cần voice ID."); }
        return Send("api/tts/conversation", new { turns = ts, format, speed, silence_duration = pause }, false, ct);
    }
    private async Task<Audio> Send(string path, object body, bool subtitles, CancellationToken ct)
    {
        await serial.WaitAsync(ct);
        try
        {
            var before = await Check(ct);
            using var q = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body, options: Json) };
            using var r = await http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, ct);
            var bytes = await ReadBounded(r, ct);
            Audio result;
            if (subtitles)
            {
                using var doc = JsonDocument.Parse(bytes);
                var root = doc.RootElement;
                if (root.GetProperty("sample_rate").GetInt32() != 48000) throw new InvalidDataException("Tần số phản hồi không phải 48 kHz.");
                var data = root.GetProperty("audio_base64").GetBytesFromBase64();
                var format = root.GetProperty("format").GetString() ?? "";
                ValidateAudio(data, format);
                result = new(data, format, root.GetProperty("srt").GetString() ?? "");
            }
            else
            {
                string media = r.Content.Headers.ContentType?.MediaType ?? "";
                string format = media switch { "audio/wav" or "audio/x-wav" or "audio/wave" => "wav", "audio/mpeg" => "mp3", _ => throw new InvalidDataException("Content-Type audio không hợp lệ: " + media) };
                ValidateAudio(bytes, format);
                if (r.Headers.TryGetValues("X-Sample-Rate", out var rates) && rates.FirstOrDefault() != "48000")
                    throw new InvalidDataException("Tần số phản hồi không phải 48 kHz.");
                result = new(bytes, format);
            }
            var after = await Check(ct);
            if (before.Engine != after.Engine || before.Precision != after.Precision || before.Backend != after.Backend || before.Device != after.Device) throw new InvalidOperationException("CIT đổi model trong khi tạo. Đã bỏ kết quả.");
            return result;
        }
        finally { serial.Release(); }
    }
    public static void ValidateAudio(byte[] b, string fmt)
    {
        if (fmt == "wav") { _ = Wave.Read(b); return; }
        if (fmt == "mp3" && b.Length > 4 && (b.AsSpan(0,3).SequenceEqual("ID3"u8) || b[0] == 0xff && (b[1] & 0xe0) == 0xe0)) return;
        throw new InvalidDataException("Dữ liệu âm thanh không đúng định dạng.");
    }
    // The public streaming endpoint does not offer speed/seed. Consumer gets chunks, not an exported WAV.
    public async Task StreamPcm(string text, string voiceId, Stream destination, CancellationToken ct)
    {
        CheckText(text);
        await serial.WaitAsync(ct);
        try
        {
            var before = await Check(ct);
            using var q = new HttpRequestMessage(HttpMethod.Post, "stream") { Content = JsonContent.Create(new { text, voice_id = voiceId }) };
            using var r = await http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!r.IsSuccessStatusCode || r.Content.Headers.ContentType?.MediaType is not ("audio/wav" or "audio/x-wav"))
                throw new HttpRequestException("Không nhận được luồng WAV của CIT.");
            using var src = await r.Content.ReadAsStreamAsync(ct);
            await src.CopyToAsync(destination, ct);
            var after = await Check(ct);
            if (after.Engine != before.Engine || after.Precision != before.Precision) throw new InvalidOperationException("CIT đổi model trong khi streaming.");
        }
        finally { serial.Release(); }
    }
    public void Dispose() { http.Dispose(); serial.Dispose(); }
}
