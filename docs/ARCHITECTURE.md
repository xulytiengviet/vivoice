# Hợp đồng tích hợp ViVoice v0.1
## Tái sử dụng trước
ViCore integration.v1.json và recipes.json định nghĩa nguồn CVNSS4.0, TinyKk registry, B27-G2P, Bila-G2P, Bila-TTS. Speech recipe ưu tiên phoneme ABI, phương ngữ, dữ liệu có quyền, latency và intelligibility. Xem upstream-lock.json.

UI WinForms -> ViVoice.Core (job queue tuần tự, CVSS adapter, file parser, timeline) -> CIT public HTTP -> **existing official VieNeu v3 Turbo** -> audio + SRT. Không nhúng API server hoặc kéo lại inference engine. Giữ engine chạy trong CIT; frontend không đổi model tự động.

Chỉ public GET health/voices và POST generate, generate-with-subtitles, conversation, stream. No LAN/proxy/redirect. Kiểm tra engine chính xác trước/sau request và WAV/JSON/sample rate. Không thể khóa trạng thái model đang sống bên CIT: nếu người dùng đổi model rồi đổi lại, pre/post không phát hiện được; không đổi trong job. Raw input không gửi ra mạng ngoài loopback. Giới hạn phản hồi 128 MiB, văn bản 20k ký tự/lượt, có cancellation. Các byte WAV/MP3 trả từ CIT giữ nguyên metadata; mixer SRT mới gắn LIST/INFO ICMT AI-generated.

## Phân tầng
1. CVNSS4.0/CQN: spelling/structured IR, không tự giả định khả nghịch. CvnssFrontEnd đọc blob đã khóa, xác nhận candidate, giữ raw.
2. Phoneme: registry B27-G2P xuất chuỗi IPA/SEA; V0.1 public API chỉ nhận CQN (CIT chạy SEA-G2P). Không nhét CVSS vào ID pretrained. Chuyển âm vị trực tiếp là backend tương lai, cần parity.
3. Audio token ABI: VieNeu v3 Turbo 419 text tokens, 16 audio codebooks, vocab 1024, hidden 768, speaker 192. Student chỉ sử dụng teacher phoneme IDs đã khóa, đầu ra mã codec; không trộn ID.
4. Native CDCABI: discovery 0x200, T5 packed per-row, Base27 lowercase + space (không dùng để mã hoá Unicode tùy ý). ABI candidate chưa freeze, binary local phải có quyền và xác minh digest. TritCore được nêu là nghiên cứu, không linked.
5. Weight export: per-row scale/packing, phải học lại/benchmark; không chuyển trực tiếp model sang ternary rồi coi chất lượng tương đương.

## Phạm vi chức năng
Native text/voice selection/cloned preset usage/emotion/pause/speed/dictionary applied/MP3-WAV/SRT text/conversation/TXT/DOCX/batch/timeline + playback and current history. Advanced PDF, clone creation, original saved history, sentence editing, original CIT stream UI and advanced dubbing use original CIT window; not a duplicate UI and not new native implementations. CIT contains alternative models but ViVoice client rejects them; the original separate CIT UI remains controlled by the user.
