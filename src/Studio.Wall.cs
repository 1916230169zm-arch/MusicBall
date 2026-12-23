using L = MusicBall.Localize;
using Microsoft.Win32;
using SkiaSharp;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MusicBall;

public partial class Studio
{
    const string WallPictures="*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.tiff;*.tif;*.avif";
    const string WallMovies="*.mp4;*.mov;*.mkv;*.webm;*.avi;*.m4v;*.wmv;*.gif;*.mpg;*.mpeg";
    WallMedia? flatMedia,spaceMedia;
    WallMedia? CustomWall
    {
        get=>Mode3D==0?flatMedia:spaceMedia;
        set {if(Mode3D==0)flatMedia=value;else spaceMedia=value;}
    }

    async void ChooseWall(object sender,RoutedEventArgs e)
    {
        if(!CanImport)return;
        var dialog=new OpenFileDialog {
            Title=L.Text("选择背景图片或静音视频"),
            Filter=L.Text("图片和视频|")+WallPictures+";"+WallMovies+L.Text("|图片|")+WallPictures+L.Text("|视频|")+WallMovies
        };
        if(dialog.ShowDialog(this)==true)await LoadWallAsync(dialog.FileName);
    }

    internal async Task LoadWallAsync(string file)=>await ImportWall(file,null);
    async Task ImportWall(string file,double? brightness)
    {
        if(!CanImport || closeRequested)return;
        bool playing=audio.Running;
        BeginJob(L.Text("正在读取背景"),Path.GetFileName(file),true);
        var token=job!.Token;
        try
        {
            var source=await WallMedia.OpenAsync(file,token);
            token.ThrowIfCancellationRequested();
            // A reselected path may contain an edited version of the same file.
            ReleaseWall();
            CustomWall=brightness is double light?source with {Light=light}:source;
            DisplayWall();
            Rebuild();
            if(brightness==null)WallBar.BringIntoView();
        }
        catch(OperationCanceledException) {}
        catch(Exception ex) {if(!closeRequested)ShowWallError(ex);}
        finally {EndJob();}
        if(playing && !closeRequested)Play();
    }

    void RemoveWall(object sender,RoutedEventArgs e)
    {
        CustomWall=null;
        DisplayWall();
        if(Ready)Rebuild();
    }
    void DisplayWall()
    {
        applyingWall=true;
        try
        {
            var media=CustomWall;
            for(int i=0;i<Papers.Children.Count;i++)
                ((RadioButton)Papers.Children[i]).IsChecked=media==null && i==WallIndex;
            if(media==null || previewWall==null)WallWarning.Visibility=Visibility.Collapsed;
            WallName.Text=media==null?L.Text(paperNames[WallIndex]):media.Movie?L.Text("静音视频"):L.Text("自选图片");
            WallAction.Text=media==null?L.Text("图片 / 视频"):L.Text("更换素材");
            WallOptions.Visibility=media==null?Visibility.Collapsed:Visibility.Visible;
            if(media==null)return;
            WallFile.Text=Path.GetFileName(media.FileName);
            WallFile.ToolTip=media.FileName;
            WallInfo.Text=media.Movie?L.Text("静音 · ")+Clock(media.Duration):"";
            WallLight.Value=media.Light*100;
            WallAnchor.Value=media.Anchor*100;
            (media.Contain?WallContain:WallCover).IsChecked=true;
            WallVideo.Visibility=media.Movie?Visibility.Visible:Visibility.Collapsed;
            if(media.Movie)
            {
                (media.Loop?WallLoop:WallHold).IsChecked=true;
                WallStart.TickFrequency=WallStart.SmallChange=1d/media.Fps;
                WallStart.Maximum=(media.Frames-1)/(double)media.Fps;
                WallStart.Value=media.InPoint;
            }
            DisplayWallValues(media);
        }
        finally {applyingWall=false;}
    }
    void DisplayWallValues(WallMedia media)
    {
        WallCrop.Visibility=media.Contain?Visibility.Collapsed:Visibility.Visible;
        WallAnchorValue.Text=WallAnchor.Value==50?L.Text("居中"):$"{WallAnchor.Value:0}%";
        WallLightValue.Text=$"{WallLight.Value:0}%";
        if(media.Movie)
        {
            long ticks=(long)Math.Round(media.InPoint*100);
            WallStartValue.Text=$"{ticks/6000:00}:{ticks/100%60:00}.{ticks%100:00}";
        }
    }
    void SwitchWall(object sender,RoutedEventArgs e)
    {
        if(!IsInitialized || applyingWall || CustomWall is not { } media)return;
        CustomWall=media=media with {
            Contain=WallContain.IsChecked==true,
            Loop=!media.Movie || WallLoop.IsChecked==true
        };
        DisplayWallValues(media);
        if(Ready)Rebuild();
    }
    void AdjustWall(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(!IsInitialized || applyingWall || CustomWall is not { } media)return;
        CustomWall=media=media with {
            Light=WallLight.Value/100,
            Anchor=WallAnchor.Value/100,
            InPoint=media.Movie?WallStart.Value:0
        };
        DisplayWallValues(media);
        if(Ready){defer.Stop();defer.Start();}
    }
    void ResetWallValue(object sender,MouseButtonEventArgs e)
    {
        if(sender==WallLight)WallLight.Value=70;
        else if(sender==WallAnchor)WallAnchor.Value=50;
        else WallStart.Value=0;
        e.Handled=true;
    }
    void ShowWallError(Exception ex)
    {
        string message=L.Text(ex.GetBaseException().Message);
        WallWarning.Text=L.Text("背景加载失败。")+(message.Length>160?message[..160]+"…":message);
        WallWarning.Visibility=Visibility.Visible;
        WallWarning.BringIntoView();
    }

    PreviewWall? previewWall;
    double lastPicture;
    void ReleaseWall()
    {
        previewWall?.Dispose();
        previewWall=null;
        WallWarning.Visibility=Visibility.Collapsed;
    }
    SKBitmap? GetWallFrame(WallMedia? media,double picture)
    {
        int width=bitmap.PixelWidth,height=bitmap.PixelHeight;
        if(previewWall!=null && (media==null || !previewWall.Matches(media,width,height)))ReleaseWall();
        if(media==null)return null;
        previewWall??=new PreviewWall(media,width,height,Dispatcher,WallReady);
        return previewWall.Get(media.FrameAt(picture-begin));
    }
    void WallReady(PreviewWall source,Exception? error)
    {
        if(closeRequested || source!=previewWall || scene==null)return;
        if(error!=null){ShowWallError(error);return;}
        // During playback only the audio/ending clock may advance the scene.
        // On pause preserve the exact corrected time and range, even in the
        // silent landing beyond the selected end.
        if(audio.Running || endingTimer!=null)return;
        try {DrawPicture(lastPicture);}
        catch(Exception ex){ShowWallError(ex);}
    }
}
