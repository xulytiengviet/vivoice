# Run on the user's Windows PC with CIT Voice Studio open.
[CmdletBinding()]
param([switch]$Synthesize,[switch]$ConfirmRights)
$ErrorActionPreference='Stop'
$api='http://127.0.0.1:8001'
$allowed=@('VieNeu-TTS-v3-Turbo (int8)','VieNeu-TTS-v3-Turbo (fp32)','VieNeu-TTS-v3-Turbo (GPU)','VieNeu-TTS v3 Turbo (ONNX int8 CPU)')
$h=Invoke-RestMethod "$api/health" -TimeoutSec 10
if ($h.status -ne 'ok' -or $h.engine -cnotin $allowed -or $h.sample_rate -ne 48000) {throw "Chọn VieNeu v3 Turbo trong CIT. Hiện tại: $($h.engine), $($h.status)."}
$voices=@(Invoke-RestMethod "$api/voices" -TimeoutSec 10)
if ($voices.Count -eq 0) {throw 'Không có giọng.'}
$h | ConvertTo-Json -Depth 4
"Voice count: $($voices.Count)"
if ($Synthesize) {
  if (-not $ConfirmRights) {throw 'Thêm -ConfirmRights khi có quyền sử dụng giọng và nội dung.'}
  $v=$voices | Where-Object {-not $_.isCloned} | Select-Object -First 1
  if (-not $v) {throw 'Không có preset.'}
  $body=@{text='Xin chào! Đây là phép thử ViVoice.';voice_id=$v.id;format='wav';speed=1.0} | ConvertTo-Json -Compress
  $r=Invoke-RestMethod "$api/api/tts/generate-with-subtitles" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body)) -TimeoutSec 180
  if ($r.format -ne 'wav' -or $r.sample_rate -ne 48000 -or !$r.audio_base64 -or !$r.srt) {throw 'Audio/SRT không đạt hợp đồng.'}
  $after=Invoke-RestMethod "$api/health" -TimeoutSec 10
  if($after.engine -cne $h.engine -or $after.precision -cne $h.precision -or $after.status -ne 'ok'){throw 'Model đổi trong khi thử.'}
  $bytes=[Convert]::FromBase64String($r.audio_base64)
  if ($bytes.Length -lt 44 -or [Text.Encoding]::ASCII.GetString($bytes,0,4) -ne 'RIFF') {throw 'WAV lỗi'}
  $dest=Join-Path $env:TEMP ("ViVoice-smoke-"+[guid]::NewGuid())
  [IO.File]::WriteAllBytes("$dest.wav",$bytes)
  [IO.File]::WriteAllText("$dest.srt",$r.srt,[Text.UTF8Encoding]::new($false))
  @{wav="$dest.wav";srt="$dest.srt";voice=$v.id;duration=$r.duration_seconds;rtf=$r.rtf;sha256=(Get-FileHash "$dest.wav").Hash;status='live WAV/SRT smoke, AI-generated'} | ConvertTo-Json
}
