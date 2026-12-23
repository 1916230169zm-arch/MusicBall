using L = MusicBall.Localize;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MusicBall;

public partial class Studio
{
    string stageWords="";
    int Mode3D=>Flat.IsChecked==true?0:Wind.IsChecked==true?5:PianoRain.IsChecked==true?4:
        Neon.IsChecked==true?3:Crystal.IsChecked==true?2:1;
    int flatWall,spaceWall;
    bool applyingWall;
    int WallIndex=>Mode3D==0?flatWall:spaceWall;
    readonly string[] paperNames=["随场景","暗夜剧场","晴空云海","琥珀木纹","极光星河","象牙石纹","蓝灰板墙"];

    void PrepareWalls()
    {
        for(int i=0;i<paperNames.Length;i++)
        {
            Brush paint;
            if(i==0)
            {
                var stops=new GradientStopCollection();
                Color[] colors=[Color.FromRgb(151,223,247),Color.FromRgb(92,107,220),Color.FromRgb(219,117,213),Color.FromRgb(255,173,140)];
                for(int k=0;k<4;k++) {stops.Add(new(colors[k],k*.25));stops.Add(new(colors[k],(k+1)*.25));}
                paint=new LinearGradientBrush(stops,33);
            }
            else
            {
                using var wall=new WallPaper(i);
                using var pixels=new SkiaSharp.SKBitmap(132,96,SkiaSharp.SKColorType.Bgra8888,SkiaSharp.SKAlphaType.Opaque);
                using(var g=new SkiaSharp.SKCanvas(pixels))
                {
                    g.Scale(.184f,.184f);
                    g.Translate(0,-(i==6?410:238));
                    wall.Draw(g,new SkiaSharp.SKPoint(360,640),0);
                }
                var src=BitmapSource.Create(132,96,96,96,PixelFormats.Bgra32,null,
                    pixels.GetPixels(),pixels.ByteCount,pixels.RowBytes);
                paint=new ImageBrush(src){Stretch=Stretch.UniformToFill};
            }
            paint.Freeze();
            var choice=new RadioButton {Style=(Style)FindResource("paper"),GroupName="PaperFinish",
                Tag=i,ToolTip=L.Text(paperNames[i]),Background=paint};
            System.Windows.Automation.AutomationProperties.SetName(choice,L.Text(paperNames[i]));
            choice.Checked+=WallChanged;
            Papers.Children.Add(choice);
        }
    }
    void WallChanged(object sender,RoutedEventArgs e)
    {
        if(applyingWall)return;
        int index=(int)((RadioButton)sender).Tag;
        if(Mode3D==0)flatWall=index;
        else spaceWall=index;
        CustomWall=null;
        DisplayWall();
        if(Ready)Rebuild();
    }
    void SetWords(string text)
    {
        stageWords=text;
        Lyrics.Content=string.IsNullOrWhiteSpace(text)?L.Text("＋ 琴键歌词"):L.Text("编辑歌词");
    }
    void PrepareStage()
    {
        PrepareWalls();
        ImageBrush Thumbnail(int style)
        {
            var notes=Enumerable.Range(0,14).SelectMany(i=>Enumerable.Range(0,style is 1 or 4 ? 3:1)
                .Select(j=>new Note(.28*i,.28*i+.18,62+(i*5%12)-j*8,85))).ToArray();
            var music=new Score(notes,4.4);
            var cfg=new Settings(Caption:"",Stage:style,Theme:style==0?4:0,Seed:style==1?15:4,Zoom:1.03);
            using var scene=new Scene(new Route(Analysis.ForScore(music),cfg,music),cfg);
            int w=cfg.Wide?640:360,h=cfg.Wide?360:640;
            var preview=new WriteableBitmap(w,h,96,96,PixelFormats.Pbgra32,null);
            preview.Lock();
            try
            {
                scene.Frame(preview.BackBuffer,w,h,style==4?1.24:1.07);
                preview.AddDirtyRect(new Int32Rect(0,0,w,h));
            }
            finally {preview.Unlock();}
            var region=style switch {
                0=>new Int32Rect(0,163,360,309),
                4=>new Int32Rect(89,65,462,278),
                5=>new Int32Rect(0,132,360,309),
                _=>new Int32Rect(0,151,360,277)
            };
            var thumb=new CroppedBitmap(preview,region);
            var brush=new ImageBrush(thumb){Stretch=Stretch.UniformToFill};
            brush.Freeze();
            return brush;
        }
        Theme4.Background=Thumbnail(0);
        try
        {
            Duet.Background=Thumbnail(1);
            Crystal.Background=Thumbnail(2);
            Neon.Background=Thumbnail(3);
            PianoRain.Background=Thumbnail(4);
            Wind.Background=Thumbnail(5);
        }
        catch(Exception ex)
        {
            Flat.IsChecked=true;
            Space.IsEnabled=false;
            Space.ToolTip=L.Text("3D 引擎不可用。请保留 tools 文件夹并检查显卡驱动。\n")+L.Text(ex.GetBaseException().Message);
            ToolTipService.SetShowOnDisabled(Space,true);
        }
        DisplayModes();
    }
    void DisplayModes()
    {
        bool flat=Mode3D==0;
        BallBar.Visibility=SupportsBall?Visibility.Visible:Visibility.Collapsed;
        Choices.Visibility=flat?Visibility.Visible:Visibility.Collapsed;
        SpaceChoices.Visibility=Lens.Visibility=flat?Visibility.Collapsed:Visibility.Visible;
        Finale.Visibility=Mode3D is 1 or 2 or 3?Visibility.Visible:Visibility.Collapsed;
        bool wide=Mode3D==4;
        PianoControls.Visibility=wide?Visibility.Visible:Visibility.Collapsed;
        Reroute.IsEnabled=!wide || PianoCamera.SelectedIndex!=3;
        if(wide!=(bitmap.PixelWidth>bitmap.PixelHeight))
        {
            bitmap=new WriteableBitmap(wide?960:540,wide?540:960,96,96,PixelFormats.Pbgra32,null);
            Preview.Source=bitmap;
            Preview.Width=bitmap.PixelWidth;Preview.Height=bitmap.PixelHeight;
        }
        VideoFrame.Margin=new Thickness(wide?18:32,0,wide?18:32,0);
        SceneTitle.Text=flat?L.Text("平面动画"):wide?L.Text("横屏钢琴"):L.Text("立体场景");
        UpdateExport();
        CameraZoom.ToolTip=wide?L.Text("推近可查看琴键细节。想看全键盘，可选正面全景并双击滑块复位。"):L.Text("调节 3D 画面大小，双击恢复 100%");
        CaptionLabel.Text=wide?L.Text("琴身标题"):L.Text("片头气泡");
        WithCaption.ToolTip=wide?L.Text("标题显示在钢琴的计数器上方"):L.Text("片头显示约 4 秒");
        System.Windows.Automation.AutomationProperties.SetName(WithCaption,CaptionLabel.Text);
        RouteLabel.Text=Mode3D>=4?L.Text("换个机位"):L.Text("换条路线");
        Reroute.ToolTip=Mode3D>=4?L.Text("调整环绕镜头的初始角度"):L.Text("保留碰撞时刻，重新规划路线");
        DisplayWall();
        EarlyColor.Content=flat?L.Text("提前上色"):L.Text("提前亮键");
        EarlyColor.ToolTip=flat?L.Text("关闭时，主球和伴球的短板都要撞到才亮色"):L.Text("关闭时保留琴键材质，碰撞时才出现高光");
    }
    void PickDimension(object sender,RoutedEventArgs e)
    {
        if(!IsInitialized)return;
        DisplayModes();
        if(Ready)Rebuild();
    }
    void PickSpace(object sender,RoutedEventArgs e)
    {
        if(!IsInitialized)return;
        DisplayModes();
        if(Ready)Rebuild();
    }
    void PianoChanged(object sender,SelectionChangedEventArgs e)
    {
        if(!IsInitialized || song==null || Mode3D!=4 || PianoCamera.SelectedIndex<0 || Rain.SelectedIndex<0)return;
        Reroute.IsEnabled=PianoCamera.SelectedIndex!=3;
        if(Ready)Rebuild();
    }
    void ResetLens(object sender,MouseButtonEventArgs e)=>CameraZoom.Value=100;

    void WatchEnding(object sender,RoutedEventArgs e)
    {
        if(!Ready || scene==null)return;
        Pause();
        if(defer.IsEnabled)Rebuild();
        int last=scene.Plan.Segment(Math.BitDecrement(end))-1;
        firstPlay=false;
        t=Math.Max(begin,(last<0 || scene.Plan.Legs[last].End<begin?end:scene.Plan.Legs[last].End)-1.55);
        Play();
    }

    void OpenWords(object sender,RoutedEventArgs e)
    {
        if(!Ready || scene==null)return;
        Pause();
        var plan=scene.Plan;
        var edit=new WordEditor(stageWords,plan.Legs.Take(plan.Count).Select(x=>x.End).ToArray()){Owner=this};
        if(edit.ShowDialog()!=true)return;
        SetWords(edit.Text);
        Rebuild();
        if(!string.IsNullOrWhiteSpace(stageWords) && plan.Count>0)
        {
            var labels=edit.Labels;
            int first=Array.FindIndex(labels,s=>!string.IsNullOrEmpty(s));
            if(first<0) Inform(L.Text("歌词时间和当前音乐没有对应的琴键，请确认时间标签。"));
            else
            {
                int last=Array.FindLastIndex(labels,s=>!string.IsNullOrEmpty(s));
                if(t>plan.Legs[last].End+1 || t<plan.Legs[first].End-1)
                    Seek(Math.Clamp(plan.Legs[first].End,begin,end));
            }
        }
    }
}
