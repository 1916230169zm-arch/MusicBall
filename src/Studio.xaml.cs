using L = MusicBall.Localize;
using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MusicBall;

public partial class Studio : Window
{
    WriteableBitmap bitmap=new(540,960,96,96,PixelFormats.Pbgra32,null);
    readonly Playback audio = new();
    readonly string? firstFile;
    (string WallFile,double Brightness,double Position)? neonExample;
    internal void PrepareNeonExample(string wallFile,double brightness,double position)
        =>neonExample=(wallFile,Math.Clamp(brightness,0,1),position);
    readonly DispatcherTimer defer=new() {Interval=TimeSpan.FromMilliseconds(70)};
    static readonly int[] voices=[10,0,13,9,11,24];
    bool syncing;
    int voice=0;
    Arrangement preferred=Arrangement.Melody;
    bool pickedArrangement;
    Track? song;
    Scene? scene;
    CancellationTokenSource? job;
    int theme=0, seed=15;
    double t, begin, end, playLimit;
    Stopwatch? endingTimer;
    bool dragging, resume, closeRequested, firstPlay;
    string? result;
    bool Ready=>song!=null && job==null && Curtain.Visibility!=Visibility.Visible && !Cutting;
    bool CanPlay=>song!=null && job==null && Curtain.Visibility!=Visibility.Visible;
    public Studio(string? file)
    {
        firstFile=file;
        InitializeComponent();
        applyUiLabels=Localize.Capture(this);
        InitializeLanguage();
        var a=SystemParameters.WorkArea;
        Width=Math.Min(Width,a.Width-36);
        Height=Math.Min(Height,a.Height-24);
        Theme0.Background=Thumbnails.Palette(0);
        Theme1.Background=Thumbnails.Palette(1);
        Theme2.Background=Thumbnails.Palette(2);
        Theme3.Background=Thumbnails.Palette(3);
        PrepareStage();
        Voice.SelectedIndex=Array.IndexOf(voices,voice);
        InitializeCuts();
        Preview.Source=bitmap;
        SizeChanged+=(_,_)=>Fit();
        Fit();
        defer.Tick+=(_,_)=>Rebuild();
    }

    void Fit()
    {
        bool compact=ActualHeight>0?ActualHeight<911:Height<911;
        Product.Visibility=ActualWidth>1020?Visibility.Visible:Visibility.Collapsed;
        ExportPanel.Padding=compact?new Thickness(24,10,24,11):new Thickness(30,15,30,17);
        Panel.Margin=compact?new Thickness(24,10,24,6):new Thickness(30,17,30,8);
        DropTargets.Height=compact?50:56;
        DropTargets.Margin=compact?new Thickness(0,5,0,6):new Thickness(0,9,0,10);
        Wave.Height=compact?37:49;
        Rule.Margin=compact?new Thickness(0,7,0,6):new Thickness(0,10,0,10);
        Choices.Margin=compact?new Thickness(-3,4,-10,4):new Thickness(-3,10,-10,8);
        SpaceChoices.Margin=Choices.Margin;
        Duet.Tag=Crystal.Tag=Neon.Tag=PianoRain.Tag=Wind.Tag=compact?41.0:51.0;
        Lens.Height=compact?34:40;
        Finale.Height=compact?38:44;
        PianoControls.Height=compact?38:44;
        PianoCamera.Height=Rain.Height=compact?32:35;
        Theme0.Tag=Theme1.Tag=Theme2.Tag=Theme3.Tag=Theme4.Tag=compact?41.0:51.0;
        for(int i=0;i<3;i++) Sliders.RowDefinitions[i].Height=new GridLength(compact?30:36);
        ModeHint.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
    }

    async void OnLoad(object sender,RoutedEventArgs e)
    {
        await OfferFFmpegAsync();
        if(closeRequested)return;
        await Import(firstFile);
        if(song==null && !closeRequested && firstFile!=null) await Import(null);
    }
    void OnClosing(object? sender,CancelEventArgs e)
    {
        closeRequested=true;
        if(job!=null) { e.Cancel=true; job.Cancel(); return; }
        ReleaseWall();
        defer.Stop(); CompositionTarget.Rendering-=OnFrame; audio.Dispose(); scene?.Dispose(); draft?.Dispose();song?.Dispose();
    }

    void Inform(string text)=>MessageBox.Show(this,L.Text(text),L.Text("音跃"),MessageBoxButton.OK,MessageBoxImage.Information);
    void BeginJob(string title,string line,bool busy)
    {
        ClearDropHint();
        defer.Stop(); Pause();
        job=new();
        JobTitle.Text=title; JobInfo.Text=line;
        Progress.Value=0; Progress.IsIndeterminate=busy;
        Folder.Visibility=Visibility.Collapsed;
        Cancel.IsEnabled=true; Cancel.Content=L.Text("取消");
        Curtain.Visibility=Visibility.Visible;
        Stage.IsEnabled=false; Editor.IsEnabled=false; EditPane.IsEnabled=false;CutDesk.IsEnabled=false;
    }
    void EndJob(bool show=false)
    {
        job?.Dispose(); job=null;
        if(show)
        {
            JobTitle.Text=result!.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase)?L.Text("视频已导出"):L.Text("MIDI 已保存"); JobInfo.Text=Path.GetFileName(result);
            Cancel.Content=L.Text("完成"); Cancel.IsEnabled=true;
            Folder.Visibility=Visibility.Visible;
            Progress.Value=1;
        }
        else HideCurtain();
        if(closeRequested) Close();
    }
    void HideCurtain()
    {
        Curtain.Visibility=Visibility.Collapsed;
        Stage.IsEnabled=EditPane.IsEnabled=CutDesk.IsEnabled=true;
        Editor.IsEnabled=!Cutting;
    }
    void CancelJob(object sender,RoutedEventArgs e)
    {
        if(job==null) {HideCurtain();return;}
        Cancel.IsEnabled=false; job.Cancel();
    }

    async Task Import(string? file)
    {
        if(job!=null) return;
        bool midi=file!=null && Track.IsMidi(file);
        var example=midi && file==firstFile?neonExample:null;
        neonExample=null;
        BeginJob(midi?L.Text("正在读取 MIDI 原谱"):L.Text("正在读取音乐"),file==null?L.Text("准备内置示例…"):Path.GetFileName(file),false);
        bool success=false;
        try
        {
            var mode=file==null || (!pickedArrangement && Mode3D is 4 or 5)?Arrangement.Full:preferred;
            var loaded=await Track.LoadAsync(file,job!.Token,mode,example!=null?0:voice,Report(midi?L.Text("正在准备 MIDI 演奏"):L.Text("正在分析音乐")));
            if(job.IsCancellationRequested) {loaded.Dispose(); return;}
            song?.Dispose(); scene?.Dispose(); scene=null;
            song=loaded;
            SetWords("");
            Force.Value=100;
            Song.Text=TrackName(song); Song.ToolTip=file??L.Text("原创八音盒演示曲");
            Total.Text=Clock(song.Duration);
            begin=0;end=song.Duration;
            firstPlay=file==null;
            t=firstPlay?Math.Min(10.36,end):0;
            if(example is { } startup && song.Native)
            {
                voice=song.Program;
                if(Space.IsChecked==true)Neon.IsChecked=true;
                EarlyColor.IsChecked=WithCaption.IsChecked=false;
                NetFinish.IsChecked=true;
                t=Math.Clamp(startup.Position,0,end);
            }
            TrimBar.Visibility=Visibility.Collapsed; TrimLabel.Text=L.Text("截取片段");
            SyncMusic(); Rebuild();
            if(mode!=Arrangement.Original && song.Notes==null) Hint.Text=L.Text("未识别到音高，已保留原声");
            success=true;
        }
        catch(OperationCanceledException) {}
        catch(Exception ex) {if(!closeRequested) Inform(midi?L.Text("MIDI 原谱读取失败。")+L.Text(ex.Message):ex.Message);}
        finally {EndJob();}
        if(!success || closeRequested) return;
        if(example is { } demo && song?.Native==true)
            await ImportWall(demo.WallFile,demo.Brightness);
        else if(file!=null && scene?.Plan.Count>0) Play();
    }

    Action<double> Report(string title)
    {
        var token=job!.Token;
        IProgress<double> indicator=new Progress<double>(p=>{
            if(job==null || job.Token!=token) return;
            Progress.Value=p; JobTitle.Text=$"{title}   {p:P0}";
        });
        return indicator.Report;
    }

    void SyncMusic()
    {
        if(song==null) return;
        syncing=true;
        try
        {
            var raw=song.Notes==null;
            ShowSource(song);
            Raw.IsChecked=raw;
            Lead.IsChecked=song.Mode==Arrangement.Melody;
            Poly.IsChecked=song.Mode==Arrangement.Full;
            Direct.Visibility=song.Native?Visibility.Visible:Visibility.Collapsed;
            Modes.Visibility=song.Native?Visibility.Collapsed:Visibility.Visible;
            SourceTone.Visibility=song.CanBack?Visibility.Visible:Visibility.Collapsed;
            Voice.SelectedIndex=song.UseSource && !raw?voices.Length:Array.IndexOf(voices,song.Program);
            Voice.IsEnabled=!raw;
            Voice.Opacity=raw?.4:1;
            Voice.ToolTip=raw?L.Text("切换到主旋律或多声部即可选择音色"):L.Text("选择 MIDI 演奏音色");
            SaveMidi.Visibility=raw?Visibility.Collapsed:Visibility.Visible;
            foreach(UIElement item in Sliders.Children)
                if(Grid.GetRow(item)!=1) item.Visibility=raw?Visibility.Visible:Visibility.Collapsed;
            PowerLabel.Visibility=Force.Visibility=PowerValue.Visibility=raw?Visibility.Collapsed:Visibility.Visible;
            Force.IsEnabled=song.CollisionAudio;
            UndoButton.IsEnabled=song.CanUndo;
            MusicTools.Visibility=song.CollisionAudio?Visibility.Visible:Visibility.Collapsed;
            PreviewText.Visibility=PreviewOffset.Visibility=PreviewValue.Visibility=raw?Visibility.Collapsed:Visibility.Visible;
            ModeHint.Text=raw?L.Text("正在播放原声。选主旋律或多声部，切换到撞板发声。"):
                !song.CollisionAudio?L.Text("当前播放原曲配乐。选择一种乐器即可撞板发声。"):
                song.LastEdit is { } last?$"{last.Label}   ·   {Clock(last.From)} – {Clock(last.To)}"+(song.CanUndo?L.Text("   ·   可撤销"):""):
                L.Text("进入时间线可分割、拖动拼接，或加入双排快弹片头。");
            Wave.Mark=song.LastEdit;
            Wave.Peaks=song.Data.Waveform;
            Wave.Music=song.Notes;
            Wave.ToolTip=raw?L.Text("拖动定位，下方短线表示碰撞时刻"):L.Text("音符越高，音高越高。拖动定位，方向键逐音预览");
            Fit();
        }
        finally {syncing=false;}
    }

    async void ModeClicked(object sender,RoutedEventArgs e)
    {
        if(syncing || !Ready || song==null || song.Native) return;
        var mode=sender==Raw?Arrangement.Original:sender==Lead?Arrangement.Melody:Arrangement.Full;
        if(song.Mode==mode) return;
        await Change(mode,voice);
        if(song!=null){preferred=song.Mode;pickedArrangement=true;}
    }

    async void VoiceChanged(object sender,SelectionChangedEventArgs e)
    {
        if(syncing || !Ready || song==null || Voice.SelectedIndex<0) return;
        if(Voice.SelectedIndex==voices.Length)
        {
            bool playing=audio.Running;Pause();
            song.UseSource=true; SyncMusic();
            if(playing) Play();
            return;
        }
        await Change(song.Mode,voices[Voice.SelectedIndex]);
    }

    async Task Change(Arrangement mode,int program)
    {
        if(song==null) return;
        bool playing=audio.Running;
        BeginJob(L.Text("正在切换音色"),TrackName(song),false);
        try
        {
            var old=song.Notes;
            double oldDuration=song.Duration;
            await song.ChangeAsync(mode,program,job!.Token,Report(mode==song.Mode?L.Text("正在准备音色"):L.Text("正在切换模式")));
            if(Voice.SelectedIndex!=voices.Length || mode==Arrangement.Original) song.UseSource=false;
            voice=program;
            if(song.Duration!=oldDuration) {begin=0;end=song.Duration;t=Math.Min(t,end);Total.Text=Clock(end);}
            if(!ReferenceEquals(old,song.Notes)) {scene?.Dispose();scene=null;}
        }
        catch(OperationCanceledException) {}
        catch(Exception ex) {if(!closeRequested) Inform(ex.Message);}
        finally
        {
            if(!closeRequested) {SyncMusic();Rebuild();}
            EndJob();
        }
        if(playing && !closeRequested) Play();
    }

    async void SaveMusic(object sender,RoutedEventArgs e)
    {
        if(!Ready || song?.Notes==null) return;
        Pause();
        var dialog=new SaveFileDialog {Title=L.Text("保存所选区间的 MIDI 乐谱"),Filter=L.Text("标准 MIDI 文件|*.mid"),
            DefaultExt=".mid",FileName=TrackName(song)+L.Text(" - 音跃.mid"),OverwritePrompt=true};
        if(dialog.ShowDialog(this)!=true) return;
        BeginJob(L.Text("正在保存 MIDI"),Path.GetFileName(dialog.FileName),false);
        Cancel.IsEnabled=false;
        bool success=false;
        try
        {
            string path=dialog.FileName;
            await Task.Run(()=>song.SaveScore(path,begin,end));
            result=path;success=true;
        }
        catch(Exception ex) {if(!closeRequested) Inform(ex.Message);}
        finally {EndJob(success);}
    }

    Settings Options()=>new(Density.Value/100,Speed.Value/100,theme,seed,
        WithCaption.IsChecked==true ? Caption.Text.Trim() : "",Offset.Value/1000,EarlyColor.IsChecked==true,
        Mode3D,Mode3D==0?"":stageWords,CameraZoom.Value/100,NetFinish.IsChecked==true,WallIndex,
        PianoCamera.SelectedIndex,Rain.SelectedIndex,CustomWall,Ball:SupportsBall?customBall:null);
    void EarlyChanged(object sender,RoutedEventArgs e)
    {
        if(song!=null && Ready) Rebuild();
    }
    void Rebuild()
    {
        defer.Stop();
        if(endingTimer!=null)Pause();
        if(song==null) return;
        if(song.Power!=Force.Value/100) song.SetPower(Force.Value/100);
        Wave.Music=song.Notes;
        PowerValue.Text=$"{Force.Value:0}%";
        var cfg=Options();
        var plan=scene?.Plan;
        if(scene==null || plan==null || !ReferenceEquals(plan.Music,song.Notes) || scene.Config.Theme!=cfg.Theme || scene.Config.Density!=cfg.Density || scene.Config.Speed!=cfg.Speed ||
            scene.Config.Seed!=cfg.Seed || scene.Config.Offset!=cfg.Offset || scene.Config.Stage!=cfg.Stage ||
            (cfg.Wide && scene.Config.PianoCamera!=cfg.PianoCamera))
            plan=new Route(song.Data,cfg,song.Notes);
        Wave.Route=plan;
        if(audio.Running && plan!=scene?.Plan) audio.Replan(plan);
        scene?.Dispose();scene=new Scene(plan,cfg);
        Caption.IsEnabled=WithCaption.IsChecked==true;
        Rate.Text=$"{cfg.Speed:F2} ×";
        LensValue.Text=$"{CameraZoom.Value:0}%";
        Delay.Text=$"{Offset.Value:+0;-0;0} ms";
        UpdateRange();
        Paint();
    }
    void Tune(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(song==null) return;
        PowerValue.Text=$"{Force.Value:0}%";
        Rate.Text=$"{Speed.Value/100:F2} ×";
        LensValue.Text=$"{CameraZoom.Value:0}%";
        Delay.Text=$"{Offset.Value:+0;-0;0} ms";
        defer.Stop();defer.Start();
    }
    void ClearOffset(object sender,MouseButtonEventArgs e)=>Offset.Value=0;
    void ResetForce(object sender,MouseButtonEventArgs e)=>Force.Value=100;
    void ResetPreview(object sender,MouseButtonEventArgs e)=>PreviewOffset.Value=0;
    void Calibrate(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(PreviewValue!=null) PreviewValue.Text=$"{e.NewValue:+0;-0;0} ms";
    }
    void PickTheme(object sender,RoutedEventArgs e)
    {
        theme=sender==Theme4?4:sender==Theme3?3:sender==Theme2?2:sender==Theme1?1:0;
        if(song!=null) Rebuild();
    }
    void UpdateTitle(object sender,RoutedEventArgs e)
    {
        if(song==null || changingCaption) return;
        if(Mode3D!=4 && !audio.Running && (t<begin || t>=begin+3.85)) t=begin;
        Rebuild();
    }
    void Shuffle(object sender,RoutedEventArgs e)
    {
        seed=Random.Shared.Next();
        Rebuild();
    }

    static string Clock(double value)
    {
        int tenths=(int)Math.Round(value*10);
        return $"{tenths/600:00}:{tenths/10%60:00}.{tenths%10}";
    }
    void Paint(double? displayTime=null)
    {
        if(scene==null||song==null) return;
        double picture=displayTime??t;
        if(picture==end) picture=Math.BitDecrement(end);
        if(endingTimer!=null || (picture>=begin && picture<end))
            scene.SetRange(begin,end);
        else scene.SetRange(0,scene.Plan.Duration);
        DrawPicture(picture);
        Now.Text=Clock(t);
        if(Cutting){UpdateHead();return;}
        Wave.At=t/song.Duration;Wave.InvalidateVisual();
    }
    void DrawPicture(double picture)
    {
        if(scene==null)return;
        var wall=GetWallFrame(scene.Config.Background,picture);
        bitmap.Lock();
        try
        {
            scene.Frame(bitmap.BackBuffer,bitmap.PixelWidth,bitmap.PixelHeight,picture,begin,wall);
            lastPicture=picture;
            bitmap.AddDirtyRect(new Int32Rect(0,0,bitmap.PixelWidth,bitmap.PixelHeight));
        }
        finally { bitmap.Unlock(); }
    }

    void Pause()
    {
        endingTimer=null;
        CompositionTarget.Rendering-=OnFrame;
        if(audio.Running)
        {
            try
            {
                double position=audio.Time;
                if(double.IsFinite(position)) t=Math.Min(position,playLimit);
            }
            catch (Exception ex) when(ex is NAudio.MmException or InvalidOperationException) { }
        }
        audio.Dispose();
        testStop=null;
        PlayShape.Data=Geometry.Parse("M0,0 L15,10 0,20 Z");
        PlayShape.Margin=new Thickness(3,0,0,0);
    }
    void Play(double? limit=null)
    {
        if(!CanPlay || song==null || dragging) return;
        if(defer.IsEnabled && !Cutting) Rebuild();
        playLimit=limit??end;
        if(t<begin || t>=end || firstPlay) t=begin;
        firstPlay=false;
        Paint();
        try
        {
            audio.Start(draft??song,scene!.Plan,t,playLimit);
            PlayShape.Data=Geometry.Parse("M0,0 H5 V19 H0 Z M10,0 H15 V19 H10 Z");
            PlayShape.Margin=new Thickness(0);
            CompositionTarget.Rendering+=OnFrame;
        }
        catch(Exception ex) {Pause(); Inform(L.Text("无法启动音频设备，仍可拖动波形、导出视频。\n")+L.Text(ex.Message));}
    }
    void OnFrame(object? sender,EventArgs e)
    {
        try
        {
            if(endingTimer!=null && scene!=null)
            {
                double now=playLimit+endingTimer.Elapsed.TotalSeconds;
                Paint(Math.Min(scene.Finish,now));
                if(now>=scene.Finish)Pause();
                return;
            }
            if(!audio.Running)return;
            // Query the device on each compositor tick. Account for the
            // buffered frame that WPF presents on the next display refresh.
            t=Math.Min(audio.Time,playLimit);
            if(t>=playLimit)
            {
                double? hit=testStop;
                Pause();
                t=playLimit;
                if(hit.HasValue) Seek(hit.Value);
                else if(!Cutting && scene!=null && scene.Config.Stage!=0 && playLimit==end && scene.Finish>end)
                {
                    // Continue only the silent physical landing. The score,
                    // selection and all MIDI events end at the audio cut.
                    endingTimer=Stopwatch.StartNew();
                    PlayShape.Data=Geometry.Parse("M0,0 H5 V19 H0 Z M10,0 H15 V19 H10 Z");
                    PlayShape.Margin=new Thickness(0);
                    CompositionTarget.Rendering+=OnFrame;
                }
                else Paint(Math.BitDecrement(playLimit));
                return;
            }
            // The playhead always belongs to the audio device. A display
            // correction must never become the seek position on resume.
            var shown=Math.Clamp(t+(song?.Notes==null?0:PreviewOffset.Value/1000),begin,Math.BitDecrement(playLimit));
            int confirmed=audio.Confirmed;
            if(scene!=null && confirmed<scene.Plan.Count)
                shown=Math.Min(shown,Math.BitDecrement(scene.Plan.Legs[confirmed].End));
            Paint(shown);
        }
        catch(Exception ex) {Pause(); Inform(ex.Message);}
    }
    void PlayClick(object sender,RoutedEventArgs e)
    {
        if(audio.Running || endingTimer!=null) Pause(); else Play();
        e.Handled=true;
    }
    void Seek(double to)
    {
        if(!CanPlay || song==null) return;
        if(Cutting){Scrub(Strip.IndexAt(to),to);return;}
        firstPlay=false;
        t=Math.Clamp(to,0,song.Duration);Paint();
    }
    void Step(int d)
    {
        if(scene==null || !CanPlay || song==null) return;
        Pause();
        var plan=scene.Plan;
        int index=d<0 ? plan.Segment(Math.BitDecrement(t))-1 : plan.Segment(t);
        Seek(index<0?0:index>=plan.Count?plan.Duration:plan.Legs[index].End);
    }
    void Previous(object sender,RoutedEventArgs e)=>Step(-1);
    void Next(object sender,RoutedEventArgs e)=>Step(1);
    void OnKey(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape && Curtain.Visibility==Visibility.Visible) {CancelJob(sender,e); e.Handled=true;return;}
        if(Cutting){if(job==null) CutKey(e);return;}
        if(!Ready && !(job==null && song==null)) return;
        if(e.Key==Key.O && Keyboard.Modifiers==ModifierKeys.Control) {Choose(sender,e);e.Handled=true;return;}
        if(WallBar.IsKeyboardFocusWithin && e.Key is Key.Left or Key.Right or Key.Home or Key.End) return;
        if(UiLanguage.IsKeyboardFocusWithin || UiLanguage.IsDropDownOpen || PianoCamera.IsKeyboardFocusWithin || Rain.IsKeyboardFocusWithin ||
            PianoCamera.IsDropDownOpen || Rain.IsDropDownOpen) return;
        if(Keyboard.FocusedElement is TextBox)
        {
            if(e.Key==Key.Enter || e.Key==Key.Escape) { PlayButton.Focus(); e.Handled=true; }
            return;
        }
        if(e.Key==Key.Z && Keyboard.Modifiers==ModifierKeys.Control && song?.CanUndo==true)
        {UndoEdit(sender,e);e.Handled=true;return;}
        if(e.Key==Key.Space) PlayClick(sender,e);
        if(e.Key==Key.Home) {Pause();Seek(begin);e.Handled=true;}
        if((e.Key==Key.Left || e.Key==Key.Right) && Keyboard.FocusedElement is not Slider)
        {Step(e.Key==Key.Left?-1:1);e.Handled=true;}
    }
    void WaveDown(object sender,MouseButtonEventArgs e)
    {
        if(!Ready) return;
        resume=audio.Running; Pause(); dragging=true; Wave.CaptureMouse(); PlayButton.Focus();
        WaveMove(sender,e); e.Handled=true;
    }
    void WaveMove(object sender,MouseEventArgs e)
    {
        if(dragging && song!=null) Seek(e.GetPosition(Wave).X/Wave.ActualWidth*song.Duration);
    }
    void WaveUp(object sender,MouseButtonEventArgs e)
    {
        if(!dragging) return;
        WaveMove(sender,e);
        Wave.ReleaseMouseCapture();
    }
    void WaveLost(object sender,MouseEventArgs e)
    {
        if(!dragging) return;
        dragging=false;
        if(resume && t>=begin && t<end) Play();
    }

    void ToggleTrim(object sender,RoutedEventArgs e)
    {
        bool open=TrimBar.Visibility==Visibility.Visible;
        TrimBar.Visibility=open?Visibility.Collapsed:Visibility.Visible;
        TrimLabel.Text=open?L.Text("截取片段"):L.Text("收起");
        UpdateRange();
    }
    void SetIn(object sender,RoutedEventArgs e)
    {
        Pause();
        if(t>=end-.03) { Inform(L.Text("起点需要早于终点，请先在波形上定位。")); return; }
        begin=t; UpdateRange();Paint();
    }
    void SetOut(object sender,RoutedEventArgs e)
    {
        Pause();
        if(t<=begin+.03) {Inform(L.Text("终点需要晚于起点，请先在波形上定位。"));return;}
        end=t; UpdateRange();Paint();
    }
    void ResetTrim(object sender,RoutedEventArgs e)
    {
        if(song==null) return;
        begin=0;end=song.Duration;UpdateRange();Paint();
    }
    void UpdateRange()
    {
        if(song==null || scene==null) return;
        bool cut=begin>0 || end<song.Duration;
        Wave.From=begin/song.Duration; Wave.To=end/song.Duration;
        Wave.InvalidateVisual();
        int count=scene.Plan.CountIn(begin,end);
        HitCount.Text=L.Format("{0} 次", count);
        Hint.Text=TrimBar.Visibility==Visibility.Visible || cut ? L.Format("选段  {0} – {1}  ·  {2} 次", Clock(begin), Clock(end), count) :
            song.Notes!=null && !song.Native && song.Source!=null && song.LastEdit==null ?
                L.Format("转写 {0} 个音符   ·   精确落键请拖入 MIDI 原谱", count) :
            song.Notes!=null ? L.Format("{0} 个音符   ·   {0} 次碰撞", count) :
            count==0 ? L.Text("未检测到明显起音，可提高密度或换一首歌") : L.Text("切换到主旋律或多声部即可转为 MIDI");
        UpdateExport();
        if(!cut && TrimBar.Visibility!=Visibility.Visible && Mode3D is 4 or 5 && song.Notes==null)
            Hint.Text=L.Text("原声按节奏落球，选多声部可按音高演奏");
    }

    void UpdateExport()
    {
        bool wide=Mode3D==4;
        HD.ToolTip=wide?"1280 × 720":"720 × 1280";
        FullHD.ToolTip=wide?"1920 × 1080":"1080 × 1920";
        bool cut=song!=null && (begin>0 || end<song.Duration);
        SaveLabel.Text=cut?L.Format("导出片段  ·  {0:0.0} 秒", (end-begin)):L.Text("导出 MP4");
    }

    async void Save(object sender,RoutedEventArgs e)
    {
        if(!Ready || scene==null || song==null) return;
        Pause();
        var dialog=new SaveFileDialog { Title=L.Text("保存音乐球视频"),Filter=L.Text("MP4 视频|*.mp4"), DefaultExt=".mp4",
            FileName=TrackName(song)+L.Text(" - 音乐球.mp4"),OverwritePrompt=true };
        if(dialog.ShowDialog(this)!=true) return;
        await ExportTo(dialog.FileName);
    }
    internal async Task ExportTo(string path)
    {
        if(!Ready || song==null) return;
        Rebuild();
        int width=HD.IsChecked==true?720:1080, fps=F30.IsChecked==true?30:60;
        var cfg=scene!.Config;
        string title=L.Text("正在生成视频");
        BeginJob(title,Path.GetFileName(path),false);
        var token=job!.Token;
        bool success=false;
        try
        {
            var status=new Progress<double>(p=>{
                if(job==null || job.Token!=token) return;
                Progress.Value=p; JobTitle.Text=$"{title}   {p:P0}";
            });
            await song.RenderAsync(path,scene.Plan,cfg,width,fps,begin,end,((IProgress<double>)status).Report,token);
            result=path;success=true;
        }
        catch(OperationCanceledException) {}
        catch(Exception ex) {if(!closeRequested) Inform(ex.Message);}
        finally {EndJob(success);}
    }
    void ShowFile(object sender,RoutedEventArgs e)
    {
        HideCurtain();
        if(result!=null) Process.Start(new ProcessStartInfo("explorer.exe") {Arguments=$"/select,\"{result}\"", UseShellExecute=true});
    }
}
