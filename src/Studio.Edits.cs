using L = MusicBall.Localize;
using Microsoft.Win32;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MusicBall;

public partial class Studio
{
    const string IntroFormat="MusicBall.RollIntro.1";
    static string DefaultTip=>L.Text("点击标尺定位，拖动色块换序，拖白边修剪。滚轮缩放时间线。");
    sealed record Snapshot(Timeline Timeline,int Selection,double Position);
    readonly List<Snapshot> back=new(),forward=new();
    readonly List<string> paths=new();
    Timeline? sequence, opened;
    Track? draft;
    int selected;
    double oldPosition,oldFrom,oldTo,zoom=1;
    bool oldFirst,setup;
    bool Cutting=>sequence!=null;
    int CustomIndex=>Phrases.Names.Length;
    double endOfSong=>song?.Duration??0;
    static string SecondsText(double v)=>v.ToString("0.##########",CultureInfo.InvariantCulture);
    static double ReadTime(string s,double total)
    {
        if(!double.TryParse(s.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var t) ||
           !double.IsFinite(t) || t<0 || t>total+.00001)
            throw new ArgumentException(L.Format("请输入 0 到 {0} 之间的秒数。", SecondsText(total)));
        return Math.Min(t,total);
    }
    void InitializeCuts()
    {
        SetPhraseNames();
        Strip.Viewport=StripScroll;
        Strip.SeekRequested=Scrub;
        Strip.Moved=(i,gap)=>Transform(seq=>seq.Move(i,gap),gap>i?gap-1:gap);
        Strip.Trimmed=(i,a,b)=>Transform(seq=>seq.Trim(i,a,b),i);
        Strip.Zoom=mult=>SetZoom(zoom*mult);
        IntroArt.Background=Thumbnails.Roll();
    }

    void OpenEditor(object sender,RoutedEventArgs e)
    {
        if(!Ready || song?.BaseScore==null || !song.CollisionAudio)return;
        Pause();
        if(defer.IsEnabled)Rebuild();
        oldPosition=t;oldFrom=begin;oldTo=end;oldFirst=firstPlay;
        setup=true;
        try
        {
            opened=sequence=Timeline.Open(song.BaseScore,song.LastEdit,TrackName(song));
            draft=song.PreviewTrack(sequence.Music);
            begin=0;end=sequence.Music.Duration;firstPlay=false;
            if(sender==IntroShortcut || oldFirst) t=0;
            selected=IndexAt(t);
            zoom=1;back.Clear();forward.Clear();
            Editor.Visibility=Visibility.Collapsed; Editor.IsEnabled=false;
            Dimension.IsEnabled=false;
            EditPane.Visibility=CutDesk.Visibility=Visibility.Visible;
            Strip.Width=Math.Max(1,StripScroll.ActualWidth);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                if(Cutting && zoom==1) Strip.Width=Math.Max(1,StripScroll.ActualWidth);
            }));
            IntroTab.IsChecked=true;
            Placement.SelectedIndex=0;Patch.SelectedIndex=0;Weight.Value=100;Shift.Value=0;
            if(PhraseSource.SelectedIndex<0)PhraseSource.SelectedIndex=CustomIndex;
            Tempo.Text="128";CountIn.IsChecked=false;
            FileFrom.Text="0";FileTo.Text="";
            SideScroll.ScrollToTop();StripScroll.ScrollToLeftEnd();
            RefreshLocal();
        }
        finally {setup=false;}
        Configure(sender,e);
        StripHint.Text=DefaultTip;
        RefreshStrip(true);
        Strip.Focus();
    }

    void CloseEditor(object sender,RoutedEventArgs e)=>Leave(false);
    void Leave(bool applied)
    {
        Pause();
        draft?.Dispose();draft=null;
        sequence=opened=null;back.Clear();forward.Clear();
        Strip.Clear();
        EditPane.Visibility=CutDesk.Visibility=Visibility.Collapsed;
        Editor.Visibility=Visibility.Visible;
        Editor.IsEnabled=Stage.IsEnabled=true;
        Dimension.IsEnabled=true;
        if(applied) Edited(t);
        else
        {
            t=oldPosition;begin=oldFrom;end=oldTo;firstPlay=oldFirst;
            Total.Text=Clock(endOfSong);
            SyncMusic();Rebuild();
        }
        PlayButton.Focus();
    }
    async void FinishEdit(object sender,RoutedEventArgs e)
    {
        if(song==null || sequence==null || job!=null) return;
        if(sequence==opened){Leave(false);return;}
        Pause();
        var part=sequence.Clips[selected];
        var edit=new Edit(sequence.Music,part.Start,part.End,L.Format("已拼接 {0} 个片段", sequence.Clips.Length)){Clips=sequence.Clips};
        BeginJob(L.Text("正在应用剪辑"),TrackName(song),true);
        bool success=false;
        try {await song.CommitAsync(edit,job!.Token);success=true;}
        catch(OperationCanceledException) {}
        catch(Exception ex){if(!closeRequested)Inform(ex.Message);}
        finally {EndJob();}
        if(success && !closeRequested) Leave(true);
    }

    int IndexAt(double at)
    {
        int pos=Array.FindIndex(sequence!.Clips,c=>c.End>at+1e-9);
        return pos<0?sequence.Clips.Length-1:pos;
    }
    void RefreshStrip(bool draw)
    {
        if(sequence==null || song==null)return;
        var clip=sequence.Clips[selected];
        if(draw)
        {
            var cfg=Options();
            if(scene?.Plan.Music!=draft!.Notes || scene?.Config!=cfg)
            {
                var route=new Route(draft.Data,cfg,draft.Notes);
                scene?.Dispose();scene=new Scene(route,cfg);
            }
            end=sequence.Music.Duration;
            Total.Text=Clock(end);
        }
        BackEdit.IsEnabled=back.Count>0;ForwardEdit.IsEnabled=forward.Count>0;
        EditSummary.Text=L.Format("片段 {0}/{1}    ·    {2:0.###} 秒", selected+1, sequence.Clips.Length, clip.Duration);
        Strip.Load(sequence,selected,t);
        SetFields();Paint();
    }
    void UpdateHead()
    {
        Strip.Head(t,audio.Running);
        EditClock.Text=CutStrip.Clock(t)+"  /  "+CutStrip.Clock(end);
    }
    void Scrub(int i,double at)
    {
        if(sequence==null || job!=null)return;
        if(audio.Running)Pause();
        t=Math.Clamp(at,0,end);selected=Math.Clamp(i,0,sequence.Clips.Length-1);
        StripHint.Text=DefaultTip;
        RefreshStrip(false);
    }
    void ResizeStrip(object sender,SizeChangedEventArgs e)
    {
        if(!Cutting || Strip==null)return;
        Strip.Width=Math.Max(1,StripScroll.ActualWidth*zoom);
    }
    void SetZoom(double scale)
    {
        if(sequence==null)return;
        double w=StripScroll.ViewportWidth,x=Strip.XAt(t)-StripScroll.HorizontalOffset;
        zoom=Math.Clamp(scale,1,Math.Max(1,Math.Min(48,end*260/Math.Max(w,1))));
        Strip.Width=Math.Max(1,StripScroll.ActualWidth*zoom);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            if(Cutting)StripScroll.ScrollToHorizontalOffset(Math.Max(0,Strip.XAt(t)-Math.Clamp(x,0,w)));
        }));
    }
    void ZoomIn(object sender,RoutedEventArgs e)=>SetZoom(zoom*1.65);
    void ZoomOut(object sender,RoutedEventArgs e)=>SetZoom(zoom/1.65);
    void ZoomAll(object sender,RoutedEventArgs e)=>SetZoom(1);

    Snapshot Current()=>new(sequence!,selected,t);
    void ShowSequence(Snapshot state)
    {
        if(sequence==null || song==null)return;
        Pause();
        if(!ReferenceEquals(state.Timeline.Music,sequence.Music))
        {
            var fresh=song.PreviewTrack(state.Timeline.Music);
            draft?.Dispose();draft=fresh;
        }
        sequence=state.Timeline;selected=Math.Clamp(state.Selection,0,sequence.Clips.Length-1);
        t=Math.Clamp(state.Position,0,sequence.Music.Duration);
        RefreshStrip(true);Strip.Head(t,true);
    }
    void Transform(Func<Timeline,Timeline> action,int index,double? at=null)
    {
        if(sequence==null || job!=null)return;
        Pause();
        try
        {
            var updated=action(sequence);
            if(updated==sequence) return;
            int i=Math.Clamp(index,0,updated.Clips.Length-1);
            Record(updated,i,at??updated.Clips[i].Start);
        }
        catch(Exception ex){StripHint.Text=L.Text(ex.Message);}
    }
    void Record(Timeline updated,int index,double at)
    {
        var before=Current();
        ShowSequence(new(updated,index,at));
        back.Add(before); if(back.Count>35)back.RemoveAt(0);forward.Clear();
        BackEdit.IsEnabled=true;ForwardEdit.IsEnabled=false;
        StripHint.Text=DefaultTip;
    }
    void GoBack(object sender,RoutedEventArgs e)=>HistoryStep(back,forward);
    void GoForward(object sender,RoutedEventArgs e)=>HistoryStep(forward,back);
    void HistoryStep(List<Snapshot> from,List<Snapshot> to)
    {
        if(from.Count==0 || !Cutting || job!=null)return;
        Pause();var target=from[^1];from.RemoveAt(from.Count-1);to.Add(Current());
        ShowSequence(target);StripHint.Text=DefaultTip;
    }
    void SplitClip(object sender,RoutedEventArgs e)
    {
        if(sequence==null)return;
        Pause();
        int i=IndexAt(t); Transform(seq=>seq.Split(t),i+1,t);
    }
    void JoinClips(object sender,RoutedEventArgs e)
    {
        if(sequence==null)return;
        int i=Math.Max(0,Math.Min(selected,sequence.Clips.Length-2));
        Transform(seq=>seq.Join(i),i,t);
    }
    void CopyClip(object sender,RoutedEventArgs e)=>Transform(seq=>seq.Duplicate(selected),selected+1);
    void RemoveClip(object sender,RoutedEventArgs e)=>Transform(seq=>seq.Delete(selected),selected);
    void ListenClip(object sender,RoutedEventArgs e)
    {
        if(sequence==null)return;
        Pause();var clip=sequence.Clips[selected];t=clip.Start;Play(clip.End);
    }
    void CutKey(KeyEventArgs e)
    {
        if(Strip.IsMouseCaptured)
        {
            if(e.Key==Key.Escape)Strip.CancelDrag();
            e.Handled=true;return;
        }
        if(Keyboard.FocusedElement is TextBox tb)
        {
            if(e.Key==Key.Escape){Strip.Focus();e.Handled=true;}
            return;
        }
        if(Keyboard.FocusedElement is ComboBox {IsDropDownOpen:true})return;
        bool ctrl=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        switch(e.Key)
        {
            case Key.Space:PlayClick(this,e);break;
            case Key.B when ctrl: case Key.S when !ctrl:SplitClip(this,e);break;
            case Key.D when ctrl:CopyClip(this,e);break;
            case Key.Z when ctrl:GoBack(this,e);break;
            case Key.Y when ctrl:GoForward(this,e);break;
            case Key.Delete:RemoveClip(this,e);break;
            case Key.Home:Scrub(0,0);Strip.Head(t,true);break;
            case Key.End:Scrub(sequence!.Clips.Length-1,end);Strip.Head(t,true);break;
            case Key.Escape:CloseEditor(this,e);break;
            case Key.Left:case Key.Right:
                if(Keyboard.FocusedElement is Slider or ComboBox)return;
                Step(e.Key==Key.Left?-1:1);Strip.Head(t,true);break;
            default:return;
        }
        e.Handled=true;
    }

    void SetFields()
    {
        if(setup || sequence==null)return;
        bool range=Region.IsChecked==true || Placement.SelectedIndex==2;
        var clip=sequence.Clips[selected];
        FromSeconds.Text=SecondsText(range?clip.Start:t);
        ToSeconds.Text=SecondsText(clip.End);
    }
    void Configure(object sender,RoutedEventArgs e)
    {
        if(!IsLoaded || sequence==null || setup)return;
        bool adjust=Region.IsChecked==true,intro=IntroTab.IsChecked==true,file=ImportTab.IsChecked==true;
        bool exact=NewPhrase.IsChecked==true,range=adjust||Placement.SelectedIndex==2;
        int idx=PhraseSource.SelectedIndex;
        PhraseTools.Visibility=adjust?Visibility.Collapsed:Visibility.Visible;
        IntroTools.Visibility=intro?Visibility.Visible:Visibility.Collapsed;
        PhraseSource.Visibility=exact?Visibility.Visible:Visibility.Collapsed;
        NotationBox.Visibility=exact&&idx==CustomIndex?Visibility.Visible:Visibility.Collapsed;
        FileBox.Visibility=file?Visibility.Visible:Visibility.Collapsed;
        TempoBox.Visibility=intro || exact && idx<=CustomIndex ? Visibility.Visible:Visibility.Collapsed;
        PickTail.Visibility=range?Visibility.Collapsed:Visibility.Visible;
        RangeEnd.Visibility=range?Visibility.Visible:Visibility.Collapsed;
        PositionLabel.Text=range?L.Text("生效区间（秒）"):L.Text("插入位置（秒）");
        PrependButton.Visibility=adjust?Visibility.Collapsed:Visibility.Visible;
        AddToTrack.Content=adjust?L.Text("应用到区间"):Placement.SelectedIndex switch{1=>L.Text("叠加到时间线"),2=>L.Text("替换区间"),_=>L.Text("插入到时间线")};
        PlacementHint.Text=adjust?L.Text("先在下方选中片段，或填写精确时间。只改变区间内的起音。"):
            Placement.SelectedIndex switch {1=>L.Text("与原片段同时演奏，已有内容保持原位。"),2=>L.Text("替换区间后，后面的音乐自动衔接。"),_=>L.Text("点击标尺定位，插入后其余音乐自动顺延。")};
        if(intro && (!int.TryParse(Tempo.Text,out int q)||q<96||q>160))Tempo.Text="128";
        SetFields();RollChanged(sender,e);
    }
    void RollChanged(object sender,RoutedEventArgs e)
    {
        if(!IsLoaded || !Cutting || setup)return;
        bool lead=CountIn.IsChecked==true;
        if(int.TryParse(Tempo.Text,out int bpm) && bpm is >=96 and <=160)
        {
            var clip=RollIntro.Create(lead,bpm);
            RollInfo.Text=L.Format("{0} 击   ·   {1:0.###} 秒", clip.Notes.Length, clip.Duration);
        }
        else RollInfo.Text="96 – 160 BPM";
    }
    void PositionCursor(object sender,RoutedEventArgs e)=>FromSeconds.Text=SecondsText(t);
    void PositionTail(object sender,RoutedEventArgs e)=>FromSeconds.Text=SecondsText(end);
    void PositionRange(object sender,RoutedEventArgs e)
    {
        var c=sequence!.Clips[selected];FromSeconds.Text=SecondsText(c.Start);ToSeconds.Text=SecondsText(c.End);
    }

    // External sources live in the user's chosen locations; the editor only
    // retains paths for this session and transcribes on insertion.
    void RefreshLocal()
    {
        LocalClips.ItemsSource=paths.Select(Path.GetFileName).ToArray();
        LocalClips.Visibility=paths.Count>0?Visibility.Visible:Visibility.Collapsed;
        if(paths.Count>0)LocalClips.SelectedIndex=paths.Count-1;
        InsertFile.Text=L.Text("拖入 MIDI、音频或视频");
    }
    void AddLocal(string[] files)
    {
        foreach(var path in files.Where(File.Exists))
        {
            paths.RemoveAll(x=>String.Equals(x,path,StringComparison.OrdinalIgnoreCase));
            paths.Add(path);
        }
        ImportTab.IsChecked=true;RefreshLocal();Configure(this,new RoutedEventArgs());
        SideScroll.ScrollToTop();
    }
    void PickLocal(object sender,SelectionChangedEventArgs e)
    {
        FileFrom.Text="0"; FileTo.Text="";
        if(LocalClips.SelectedIndex>=0)LocalClips.ToolTip=paths[LocalClips.SelectedIndex];
    }
    void ChooseClip(object sender,RoutedEventArgs e)
    {
        var d=new OpenFileDialog {Title=L.Text("添加素材"),Multiselect=true,Filter=MusicFilter};
        if(d.ShowDialog(this)==true)AddLocal(d.FileNames);
    }
    Point originPoint;
    void StartMaterialDrag(object sender,MouseButtonEventArgs e)
    {
        originPoint=e.GetPosition(IntroArt);
        IntroArt.CaptureMouse();IntroArt.MouseMove+=ArtMove;IntroArt.MouseLeftButtonUp+=ArtRelease;
    }
    void ArtRelease(object sender,MouseButtonEventArgs e)=>StopArt();
    void StopArt()
    {
        IntroArt.MouseMove-=ArtMove;IntroArt.MouseLeftButtonUp-=ArtRelease;
        IntroArt.ReleaseMouseCapture();
    }
    void ArtMove(object sender,MouseEventArgs e)
    {
        if(e.LeftButton!=MouseButtonState.Pressed){StopArt();return;}
        if((e.GetPosition(IntroArt)-originPoint).Length<6)return;
        StopArt();DragDrop.DoDragDrop(IntroArt,new DataObject(IntroFormat,"roll"),DragDropEffects.Copy);
    }
    bool MaterialOver(DragEventArgs e)
    {
        if(job!=null)return false;
        bool roll=e.Data.GetDataPresent(IntroFormat);
        if(!roll && !e.Data.GetDataPresent(DataFormats.FileDrop))return false;
        bool over=OnStrip(e);
        e.Effects=over || !roll?DragDropEffects.Copy:DragDropEffects.None;
        if(over)
        {
            double at=Strip.At(e.GetPosition(Strip).X);Strip.Head(at,false);
            StripHint.Text=L.Text("松开后插入到 ")+CutStrip.Clock(at);
        }
        e.Handled=true;return true;
    }
    bool OnStrip(DragEventArgs e)
    {
        var point=e.GetPosition(StripScroll);
        return point.Y>=0&&point.Y<StripScroll.ActualHeight&&point.X>=0&&point.X<StripScroll.ActualWidth;
    }
    async Task DropMaterial(DragEventArgs e)
    {
        e.Handled=true;
        bool over=OnStrip(e);
        double at=Strip.At(e.GetPosition(Strip).X);
        if(e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length>0)
        {
            AddLocal(files);
            if(!over || files.Length>1)return;
        }
        else if(!e.Data.GetDataPresent(IntroFormat)||!over)return;
        await ApplyAt(at);
    }
    async Task<(Score Clip,string Label,int Color)> GetClipAsync(CancellationToken token)
    {
        if(ImportTab.IsChecked==true)
        {
            if(LocalClips.SelectedIndex<0)throw new ArgumentException(L.Text("请选择要插入的文件。"));
            string path=paths[LocalClips.SelectedIndex];
            using var extra=await Track.LoadAsync(path,token,Arrangement.Melody,voice,
                Report(Track.IsMidi(path)?L.Text("正在读取 MIDI 原谱"):L.Text("正在提取乐句")));
            if(extra.Notes==null) throw new ArgumentException(L.Text("文件中未识别到可用的音符。"));
            var from=ReadTime(FileFrom.Text,extra.Duration);
            var to=string.IsNullOrWhiteSpace(FileTo.Text)?extra.Duration:ReadTime(FileTo.Text,extra.Duration);
            return (Edits.Excerpt(extra.Notes,from,to),extra.Name,2);
        }
        int source=PhraseSource.SelectedIndex;
        if(NewPhrase.IsChecked==true && source==CustomIndex+1)
        {
            var c=sequence!.Clips[selected];
            return (Edits.Excerpt(sequence.Music,c.Start,c.End),c.Name,c.Color);
        }
        if(!int.TryParse(Tempo.Text,out int bpm) || bpm<40 || bpm>300)
            throw new ArgumentException(L.Text("速度可填写 40 到 300 之间的整数。"));
        if(IntroTab.IsChecked==true)return (RollIntro.Create(CountIn.IsChecked==true,bpm),L.Text("双排快弹"),1);
        return source==CustomIndex ? (Phrases.Parse(Notation.Text,bpm),L.Text("自定义乐句"),3):
            (Phrases.Create(source,bpm),L.Text(Phrases.Names[source]),3);
    }
    async void PrependClip(object sender,RoutedEventArgs e)=>await ApplyAt(0);
    async void ApplyEdit(object sender,RoutedEventArgs e)=>await ApplyAt(null);
    async Task ApplyAt(double? drop)
    {
        if(sequence==null || job!=null)return;
        Pause();
        bool busy=ImportTab.IsChecked==true;
        if(busy) BeginJob(L.Text("正在读取素材"),L.Text("正在提取可演奏的音符"),false);
        try
        {
            var a=drop??ReadTime(FromSeconds.Text,end);
            var mode=drop.HasValue?InsertMode.Insert:(InsertMode)Placement.SelectedIndex;
            double b=Region.IsChecked==true||mode==InsertMode.Replace?ReadTime(ToSeconds.Text,end):a;
            int program=Patch.SelectedIndex<2?Patch.SelectedIndex-2:voices[Patch.SelectedIndex-2];
            double strength=Weight.Value/100;
            int shift=(int)Shift.Value;
            Timeline updated;
            if(Region.IsChecked==true)updated=sequence.Adjust(a,b,strength,program,shift);
            else
            {
                var (clip,label,color)=await GetClipAsync(job?.Token??CancellationToken.None);
                job?.Token.ThrowIfCancellationRequested();
                updated=sequence.Insert(a,b,clip,mode,strength,program,shift,label,color);
            }
            int index=Array.FindIndex(updated.Clips,c=>c.End>a+1e-9);
            index=Math.Clamp(index,0,updated.Clips.Length-1);
            Record(updated,index,updated.Clips[index].Start);
            StripHint.Text=L.Text("已更新「")+sequence.Clips[index].Name+L.Text("」，点「试听选段」检查，完成剪辑后可导出。");
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(!closeRequested)Inform(ex.Message);}
        finally {if(busy)EndJob();}
    }

    async void UndoEdit(object sender,RoutedEventArgs e)
    {
        if(!Ready || song?.LastEdit==null || !song.CanUndo) return;
        double at=song.LastEdit.From;
        BeginJob(L.Text("正在撤销"),TrackName(song),true);
        bool success=false;
        try { await song.CommitAsync(null,job!.Token); success=true; }
        catch(OperationCanceledException) {}
        catch(Exception ex) {if(!closeRequested) Inform(ex.Message);}
        finally {EndJob();}
        if(success && !closeRequested) Edited(at);
    }

    void Edited(double at)
    {
        begin=0;end=endOfSong;t=Math.Min(at,end);firstPlay=false;
        Total.Text=Clock(end);
        TrimBar.Visibility=Visibility.Collapsed;TrimLabel.Text=L.Text("截取片段");
        SyncMusic();Rebuild();
    }

    double? testStop;
    void TestHit(object sender,RoutedEventArgs e)
    {
        if(!Ready || song?.CollisionAudio!=true || scene==null) return;
        Pause();
        if(defer.IsEnabled) Rebuild();
        var path=scene.Plan;
        int first=path.Segment(Math.BitDecrement(begin)), last=path.Segment(Math.BitDecrement(end));
        if(first>=last) {Inform(L.Text("这段时间内没有碰撞点，请重新选段。"));return;}
        int target=Math.Clamp(path.Segment(Math.BitDecrement(t)),first,last-1);
        double at=path.Legs[target].End;
        double previous=target>first?Math.BitIncrement(path.Legs[target-1].End):begin;
        t=Math.Max(previous,at-.16);firstPlay=false;
        testStop=at;
        Play(Math.Min(at+.65,target+1<last?path.Legs[target+1].End:end));
    }
}
