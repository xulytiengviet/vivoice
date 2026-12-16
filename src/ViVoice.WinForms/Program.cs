using System.Diagnostics;
using System.Media;
using System.Net.Sockets;
using ViVoice.Core;

namespace ViVoice;

static class Program
{
    [STAThread] static int Main(string[] args)
    {
        // The CI launches the published executable without a model or visible UI.
        if (args.Contains("--self-check", StringComparer.Ordinal))
        {
            using var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (icon is null || !CitClient.Endpoint.IsLoopback) return 1;
            using var bitmap=icon.ToBitmap();
            bool orange=false, cream=false, green=false;
            for(int y=0;y<bitmap.Height;y++) for(int x=0;x<bitmap.Width;x++)
            {
                var c=bitmap.GetPixel(x,y);
                if(c.A<128) continue;
                orange |= c.R>200 && c.G>45 && c.G<175 && c.B<85;
                cream |= c.R>210 && c.G>210 && c.B>145;
                green |= c.G>c.R+10 && c.G>c.B+10 && c.R<80;
            }
            if(!orange || !cream || !green) return 2;
            ApplicationConfiguration.Initialize();
            using var window=new Studio();
            return window.Icon is not null && window.Text.StartsWith("ViVoice") ? 0 : 3;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new Studio());
        return 0;
    }
}
sealed class Studio : Form
{
    readonly CitClient cit=new();
    readonly TextBox text=new(){Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Font=new Font("Segoe UI",13)};
    readonly ComboBox voice=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=350};
    readonly ComboBox mode=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=150};
    readonly ComboBox format=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=80};
    readonly NumericUpDown speed=new(){Minimum=.75M,Maximum=1.5M,Value=1,DecimalPlaces=2,Increment=.05M,Width=82};
    readonly CheckBox subs=new(){Text="Kèm SRT",Checked=true,AutoSize=true};
    readonly CheckBox cvss=new(){Text="Nhập CVNSS4.0",AutoSize=true};
    readonly CheckBox rights=new(){Text="Tôi có quyền sử dụng nội dung / giọng",AutoSize=true};
    readonly Label state=new(){AutoSize=true,Text="Chưa kết nối • mở CIT Voice Studio",ForeColor=Color.DarkSlateGray};
    readonly Label info=new(){AutoSize=true,Text="Giọng đọc được tạo bằng AI · chỉ VieNeu v3 Turbo"};
    readonly TextBox statusLog=new(){Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,Dock=DockStyle.Fill,Font=new Font("Consolas",9)};
    readonly ListBox history=new(){Dock=DockStyle.Fill};
    readonly Button run=new(){Text="Tạo giọng",AutoSize=true,BackColor=Color.FromArgb(20,95,115),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
    readonly Button cancel=new(){Text="Dừng",AutoSize=true,Enabled=false};
    readonly Button connect=new(){Text="Kết nối / nạp giọng",AutoSize=true};
    readonly Button batch=new(){Text="Tạo hàng loạt",AutoSize=true};
    readonly Button input=new(){Text="Mở TXT / DOCX / SRT",AutoSize=true};
    readonly Button chooseRegistry=new(){Text="Gắn B27-G2P",AutoSize=true};
    readonly Button preview=new(){Text="Xem CQN / âm vị",AutoSize=true};
    CancellationTokenSource? job;
    CvnssFrontEnd? front;
    SoundPlayer? player;
    string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),"ViVoice");
    static Button Btn(string label,Action action) { var b=new Button{Text=label,AutoSize=true};b.Click+=(_,_)=>action();return b; }
    static FlowLayoutPanel Bar(params Control[] controls) { var p=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,Padding=new Padding(6),FlowDirection=FlowDirection.LeftToRight};p.Controls.AddRange(controls);return p; }
    public Studio()
    {
        Text="ViVoice 0.1.1 — Phòng thu tiếng Việt"; Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); Size=new Size(1100,760);MinimumSize=new Size(850,600);
        Font=new Font("Segoe UI",10); BackColor=Color.White;
        mode.Items.AddRange(new object[]{"Văn bản","Hội thoại","Lồng tiếng SRT"});mode.SelectedIndex=0;
        format.Items.AddRange(new object[]{"wav","mp3"});format.SelectedIndex=0;
        var header=new Label{Text="ViVoice",Font=new Font("Segoe UI",24,FontStyle.Bold),AutoSize=true,Padding=new Padding(8),ForeColor=Color.FromArgb(20,60,75)};
        var p=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(10),ColumnCount=1,RowCount=7};
        foreach(var _ in Enumerable.Range(0,4)) p.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        p.RowStyles.Add(new RowStyle(SizeType.Percent,100));p.RowStyles.Add(new RowStyle(SizeType.Absolute,145));p.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        p.Controls.Add(Bar(header,state,connect,Btn("Mở CIT gốc",OpenCit)),0,0);
        p.Controls.Add(Bar(new Label{Text="Chế độ",AutoSize=true},mode,new Label{Text="Giọng",AutoSize=true},voice,new Label{Text="Tốc độ",AutoSize=true},speed,format,subs),0,1);
        p.Controls.Add(Bar(input,batch,Btn("PDF / nhân bản / từ điển",OpenCit),chooseRegistry,cvss,preview),0,2);
        p.Controls.Add(Bar(Btn("[cười]",()=>text.SelectedText="[cười]"),Btn("[hắng giọng]",()=>text.SelectedText="[hắng giọng]"),Btn("[thở dài]",()=>text.SelectedText="[thở dài]"),Btn("[nghỉ 1s]",()=>text.SelectedText="[nghỉ 1s]"),rights),0,3);
        p.Controls.Add(text,0,4);
        var split=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Vertical,Size=new Size(1000,145),SplitterDistance=450};
        split.Panel1.Controls.Add(history);split.Panel2.Controls.Add(statusLog);p.Controls.Add(split,0,5);
        p.Controls.Add(Bar(run,cancel,Btn("Phát / mở file",Play),Btn("Dừng phát",()=>player?.Stop()),Btn("Thư mục xuất",SelectFolder),Btn("Đọc nâng cao CIT",OpenCit),info),0,6);
        Controls.Add(p);
        text.Text="Xin chào! Đây là Phòng thu ViVoice.";
        connect.Click+=async(_,_)=>await Work(Connect);
        run.Click+=async(_,_)=>await Work(Render);
        cancel.Click+=(_,_)=>job?.Cancel();
        batch.Click+=async(_,_)=>await Work(Batch);
        input.Click+=(_,_)=>Try(LoadDocument);
        chooseRegistry.Click+=(_,_)=>Try(()=>{using var d=new FolderBrowserDialog{Description="B27-G2P checkout được phép sử dụng, revision "+CvnssFrontEnd.Revision};if(d.ShowDialog()==DialogResult.OK){front=new(d.SelectedPath);Log("Đã xác minh hai blob B27-G2P.");}});
        preview.Click+=(_,_)=>Try(()=>{if(front==null)throw new InvalidOperationException("Chọn checkout B27-G2P.");var r=front.Resolve(text.Text);MessageBox.Show(this,r.Cqn+"\n\n"+r.Phones,"B27-G2P · CQN và âm vị");});
        mode.SelectedIndexChanged+=(_,_)=>{if(mode.SelectedIndex==1)Log("Hội thoại: mỗi dòng 'voice ID | nội dung'. Dùng tên ID từ danh sách giọng.");if(mode.SelectedIndex==2)Log("SRT: nhập nội dung SRT đầy đủ. WAV đúng timeline, từ chối lượt quá dài.");};
        FormClosing+=(_,e)=>{if(job!=null){e.Cancel=true;job.Cancel();Log("Đang dừng tác vụ, hãy đóng lại sau khi xong.");}};
        Shown+=async(_,_)=>await Work(Connect);
    }
    static string CitDefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs", "CIT Voice Studio", "CIT-Voice-Studio.exe");
    static bool CitProcessRunning()
    {
        var processes = Process.GetProcessesByName("CIT-Voice-Studio");
        try { return processes.Length > 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    }
    static bool StartInstalledCit()
    {
        if (CitProcessRunning()) return true;
        var path = CitDefaultPath;
        if (!File.Exists(path)) return false;
        using var started = Process.Start(new ProcessStartInfo(path)
        { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)! });
        return started is not null;
    }
    void OpenCit()=>Try(()=>{
        if (!CitProcessRunning() && StartInstalledCit())
        { Log("Đang mở CIT Voice Studio. Chờ sẵn sàng rồi kết nối."); return; }
        Process.Start(new ProcessStartInfo(CitClient.Endpoint.AbsoluteUri){UseShellExecute=true});
    });
    async Task Connect(CancellationToken ct)
    {
        state.Text="Đang kiểm tra VieNeu v3 Turbo…";
        bool attemptedStart=false;
        var deadline=Stopwatch.StartNew();
        try
        {
            while (deadline.Elapsed < TimeSpan.FromSeconds(60))
            {
                ct.ThrowIfCancellationRequested();
                using var request=CancellationTokenSource.CreateLinkedTokenSource(ct);
                request.CancelAfter(TimeSpan.FromSeconds(4));
                try
                {
                    var h=await cit.GetHealth(request.Token);
                    if(h.Status=="ok")
                    {
                        CitClient.RequireTurbo(h); // Never switch or download a model.
                        voice.DataSource=await cit.Voices(request.Token);
                        state.Text=$"{h.Engine} · {h.Device} · {h.SampleRate/1000} kHz";
                        return;
                    }
                    state.Text="Đang chờ CIT nạp mô hình…";
                }
                catch(HttpRequestException ex) when(ex.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
                {
                    if(!attemptedStart)
                    {
                        attemptedStart=true;
                        if(!StartInstalledCit())
                            throw new InvalidOperationException("Chưa mở CIT Voice Studio. Hãy mở bản CIT đã cài (nếu cài ở thư mục khác), chọn VieNeu v3 Turbo và bấm Kết nối.",ex);
                    }
                    state.Text="Đang khởi động CIT Voice Studio…";
                }
                catch(OperationCanceledException) when(!ct.IsCancellationRequested)
                {
                    state.Text="Đang chờ CIT phản hồi…";
                }
                await Task.Delay(1500,ct);
            }
            throw new TimeoutException("CIT chưa sẵn sàng sau 60 giây. Chờ VieNeu v3 Turbo nạp xong rồi bấm Kết nối.");
        }
        catch
        {
            state.Text="Chưa kết nối · kiểm tra CIT / VieNeu v3 Turbo";
            throw;
        }
    }
    void Try(Action action) { try{action();}catch(Exception e){Log(e.Message);MessageBox.Show(this,e.Message,"ViVoice");} }
    void Log(string x)=>statusLog.AppendText(DateTime.Now.ToString("HH:mm:ss")+" "+x+Environment.NewLine);
    async Task Work(Func<CancellationToken,Task> action)
    {
        if(job!=null)return;
        using var token=new CancellationTokenSource(TimeSpan.FromMinutes(30)); job=token;
        run.Enabled=connect.Enabled=batch.Enabled=input.Enabled=chooseRegistry.Enabled=preview.Enabled=false;cancel.Enabled=true;
        text.ReadOnly=true;voice.Enabled=mode.Enabled=format.Enabled=speed.Enabled=subs.Enabled=cvss.Enabled=rights.Enabled=false;
        try{await action(token.Token);}catch(OperationCanceledException){Log("Đã hủy hoặc quá thời gian.");}catch(Exception e){Log(e.Message);MessageBox.Show(this,e.Message,"ViVoice");}
        finally{job=null;run.Enabled=connect.Enabled=batch.Enabled=input.Enabled=chooseRegistry.Enabled=preview.Enabled=true;cancel.Enabled=false;text.ReadOnly=false;voice.Enabled=mode.Enabled=format.Enabled=speed.Enabled=subs.Enabled=cvss.Enabled=rights.Enabled=true;}
    }
    string VoiceId()=>voice.SelectedItem is Voice v?v.Id:throw new InvalidOperationException("Kết nối CIT và chọn giọng trước.");
    string Fmt()=>format.SelectedItem?.ToString()??"wav";
    string ConvertText(string raw)=>cvss.Checked?(front??throw new InvalidOperationException("Chưa gắn B27-G2P.")).Resolve(raw).Cqn:raw;
    void RequireRights(){if(!rights.Checked)throw new InvalidOperationException("Hãy xác nhận quyền sử dụng, kể cả giọng đã nhân bản.");}
    async Task Render(CancellationToken ct)
    {
        RequireRights(); var raw=text.Text; Audio a;
        if(mode.SelectedIndex==1)
        {
            var ts=raw.Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(l=>{var s=l.Split('|',2);if(s.Length!=2)throw new FormatException("Mỗi dòng: voice ID | văn bản");return new Turn(s[0].Trim(),ConvertText(s[1].Trim()),s[0].Trim());});
            a=await cit.Conversation(ts,Fmt(),(double)speed.Value,.4,ct);
        }
        else if(mode.SelectedIndex==2)
        {
            var cues=Timeline.Parse(raw);a=await Timeline.Dub(cues,(line,c)=>cit.Generate(ConvertText(line),VoiceId(),"wav",(double)speed.Value,false,true,c),ct);
            a=a with { Srt=raw }; Log("Lồng tiếng SRT xuất WAV, không cắt âm thanh quá dài.");
        }
        else a=await cit.Generate(ConvertText(raw),VoiceId(),Fmt(),(double)speed.Value,subs.Checked,true,ct);
        ct.ThrowIfCancellationRequested();
        Save(a,"ViVoice");
    }
    void Save(Audio a,string name){var path=Files.Save(a,folder,name);history.Items.Insert(0,path);history.SelectedIndex=0;Log("AI-generated · "+path);}
    async Task Batch(CancellationToken ct)
    {
        RequireRights(); string id=VoiceId(); using var d=new OpenFileDialog{Multiselect=true,Filter="Văn bản|*.txt;*.docx"};
        if(d.ShowDialog()!=DialogResult.OK)return;
        foreach(var file in d.FileNames){ct.ThrowIfCancellationRequested();var a=await cit.Generate(ConvertText(Documents.Read(file)),id,Fmt(),(double)speed.Value,subs.Checked,true,ct);ct.ThrowIfCancellationRequested();Save(a,Path.GetFileNameWithoutExtension(file));}
    }
    void LoadDocument(){using var d=new OpenFileDialog{Filter="Tài liệu|*.txt;*.docx;*.srt;*.pdf"};if(d.ShowDialog()!=DialogResult.OK)return;if(Path.GetExtension(d.FileName).Equals(".pdf",StringComparison.OrdinalIgnoreCase)){Log("PDF dùng trình trích chữ của CIT gốc. Chọn file ở CIT; không gửi file bằng API nội bộ.");OpenCit();return;}text.Text=Documents.Read(d.FileName);mode.SelectedIndex=Path.GetExtension(d.FileName).Equals(".srt",StringComparison.OrdinalIgnoreCase)?2:0;}
    void SelectFolder()=>Try(()=>{using var d=new FolderBrowserDialog{Description="Thư mục xuất bản thu"};if(d.ShowDialog()==DialogResult.OK)folder=d.SelectedPath;Log(folder);});
    void Play()=>Try(()=>{if(history.SelectedItem is not string path)throw new InvalidOperationException("Chọn bản thu.");player?.Stop();player?.Dispose();if(Path.GetExtension(path)==".wav"){player=new SoundPlayer(path);player.Play();}else Process.Start(new ProcessStartInfo(path){UseShellExecute=true});});
    protected override void Dispose(bool disposing){if(disposing){player?.Dispose();cit.Dispose();}base.Dispose(disposing);}
}
