using L = MusicBall.Localize;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MusicBall;

public partial class Studio
{
    BallSkin? customBall;
    bool SupportsBall=>Mode3D is 0 or 1 or 2 or 3;

    internal void PrepareBall(BallSkin value)
    {
        SetBall(value);
        if(!SupportsBall)Neon.IsChecked=true;
    }

    internal static ImageBrush BallImage(BallSkin value)
    {
        using var bytes=new MemoryStream(value.Thumbnail());
        var image=new BitmapImage();
        image.BeginInit();
        image.CacheOption=BitmapCacheOption.OnLoad;
        image.StreamSource=bytes;
        image.EndInit();
        image.Freeze();
        var brush=new ImageBrush(image){Stretch=Stretch.UniformToFill};
        brush.Freeze();
        return brush;
    }

    void SetBall(BallSkin? value)
    {
        BallIcon.Fill=value==null?null:BallImage(value);
        BallIcon.Visibility=value==null?Visibility.Collapsed:Visibility.Visible;
        EditBall.Content=value==null?L.Text("自定义小球"):L.Text("编辑小球");
        customBall=value;
        BallName.Text=value==null?L.Text("场景原球"):Path.GetFileName(value.Normal);
        BallName.ToolTip=value?.Normal;
    }

    void ChooseBall(object sender,RoutedEventArgs e)
    {
        if(!Ready || !SupportsBall)return;
        bool playing=audio.Running;
        Pause();
        var dialog=new BallDialog(this,customBall);
        if(dialog.ShowDialog()==true && dialog.Value!=customBall)
        {
            SetBall(dialog.Value);
            Rebuild();
        }
        if(playing && !closeRequested)Play();
    }
}
