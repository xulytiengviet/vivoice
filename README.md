# ViVoice — Phòng thu âm tiếng Việt
Dai-Long Ngo-Hoàng (Long Ngo) · v0.1.1 · 2026-12-16

**Một lõi tổng hợp giọng, nhiều nghiệp vụ.** ViVoice là WinForms x64 framework-dependent, dùng lại CIT Voice Studio đã cài và **chỉ** chấp nhận VieNeu-TTS v3 Turbo chính thức 48 kHz. Không tải hoặc gói thêm mô hình, không gói .NET Desktop Runtime/Python/CUDA/Supertonic/Kokoro/Nano/ZeroTTS. Đích <10 MiB cho file EXE duy nhất; CI đo và chặn vượt ngưỡng. Đây là dung lượng tăng thêm, không phải dung lượng toàn bộ hệ thống.

[Hướng dẫn sử dụng](docs/USAGE.md) · [Hợp đồng và giới hạn](docs/ARCHITECTURE.md) · [Nguồn/commit đã khóa](docs/upstream-lock.json) · [BilaVoice Trit R&D](research/README.md) · [Tải ViVoice.exe](../../releases/download/v0.1.1/ViVoice.exe) · [SHA-256](../../releases/download/v0.1.1/SHA256.txt) · [CI](../../actions)

## Giai đoạn 1
- WinForms: kết nối CIT qua public API ở loopback 127.0.0.1:8001; whitelist engine và sample rate; nạp giọng thực từ server, từ chối model khác.
- Đọc chữ, hội thoại bằng voice ID, phát WAV, xuất WAV/MP3 thực tế và SRT; batch TXT/DOCX, lồng tiếng SRT PCM mono 48 kHz (không tự cắt lời vượt khung); đọc TXT/DOCX; thẻ cảm xúc/nghỉ, tốc độ, áp dụng từ điển CIT, lịch sử phiên, hủy client.
- PDF, nhân bản giọng micro/file có cam kết quyền, quản lý giọng/từ điển, sửa từng câu, tính năng streaming nâng cao và các tùy chọn CIT khác: bàn giao giao diện gốc CIT (không gọi route private); SDK có phương thức nhận stream công khai, không phát trực tiếp trong WinForms hiện tại.
- CVNSS4.0 tùy chọn: đọc hai blob B27-G2P khóa commit từ checkout cục bộ đã có quyền. Không viết lại bộ quy tắc, không gói converter/tables. Với mã mơ hồ cần chọn rõ, ngoài bảng dùng Quốc ngữ. Giữ nguyên raw text; preview Quốc ngữ và âm vị. VieNeu public API vẫn nhận CQN, không thay tokenizer/weight IDs.
- API không tải model từ xa, không tự đổi model CIT; kiểm tra trước/sau, không chống được mọi race ngoài tiến trình. Giữ CIT ở Turbo trong cả batch.

## Giai đoạn 2 (R&D, chưa có model đã huấn luyện)
BilaVoice Trit: Student 6 lớp, 384 chiều, factorized 16×1024 audio-codebook, 419 text IDs tương thích teacher, 192 chiều speaker conditioning, các phép chiếu ternary STE. Adapter gọi CDCABI native B27/T5 & packed matvec qua ABI discovery. Ngân sách thiết kế khoảng 40 MiB gồm mục tiêu codec/clone/runtime; không có vocoder/clone encoder đã nén hoặc model xuất bản, không thể đọc thật bằng Student hiện tại. Teacher duy nhất: VieNeu-TTS v3 Turbo. Không dùng v3 Nano kể cả khi tham chiếu thiết kế Bila-TTS.

## Dùng ngay
1. PC cần Windows 10/11 x64, .NET 8 Desktop Runtime x64 và CIT Voice Studio đã cài với **VieNeu-TTS-v3-Turbo (int8)** đã nạp.
2. [Tải ViVoice.exe](../../releases/download/v0.1.1/ViVoice.exe), đối chiếu SHA256.txt, bấm đúp để chạy. Không cần giải nén hoặc cài ViVoice. Icon do Long Ngo cung cấp, nhúng trong EXE. Chưa ký Authenticode; nếu Windows/Chrome cảnh báo, dừng và kiểm tra, không tắt bảo vệ.
3. ViVoice kết nối tự động hoặc mở CIT ở đường dẫn mặc định nếu API chưa chạy; nếu CIT cài nơi khác, mở CIT thủ công rồi bấm Kết nối. Chọn giọng; xác nhận quyền sử dụng nội dung và giọng; tạo âm thanh. Mở CIT gốc nếu cần ghi âm/clone, PDF hoặc chỉnh từng câu. Không tải lại engine.
4. Tuỳ chọn kiểm thử thật: `powershell -File verify-live.ps1 -Synthesize -ConfirmRights`.

## Build
```powershell
dotnet run --project tests/ViVoice.Tests -c Release
dotnet publish src/ViVoice.WinForms -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o publish
python -m unittest discover -s research -v
python research/budget.py
```
Không phát hành mô hình/giọng mẫu. CI dùng mock cho HTTP/DSP, không có CIT thật; nghiệm thu chất lượng, thời gian, GPU/CPU và giọng nói thực cần máy Windows có CIT. Xem [nghiệm thu](docs/ACCEPTANCE.md).

## Ghi công
Tái dùng CIT Voice Studio của Cường IT và VieNeu-TTS của Phạm Nguyễn Ngọc Bảo thông qua API/runtime cài sẵn, cùng các hợp đồng ViCore. Xem NOTICE.md và điều khoản upstream. Không gắn logo/giao diện CIT sao chép; không công bố quyền phân phối converter/CDCABI chưa xác nhận.
