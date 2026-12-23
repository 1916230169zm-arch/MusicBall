using L = MusicBall.Localize;
using Microsoft.Win32;
using System.IO;
using System.Windows;

namespace MusicBall;

public partial class BallDialog : Window
{
    internal BallSkin? Value {get;private set;}

    internal BallDialog(Studio studio,BallSkin? current)
    {
        InitializeComponent();
        L.Capture(this)();
        Resources.MergedDictionaries.Add(studio.Resources);
        Owner=studio;
        MaxHeight=SystemParameters.WorkArea.Height-24;
        RestoreBall.Visibility=current==null?Visibility.Hidden:Visibility.Visible;
        if(current!=null)ShowPicture(current);
    }

    void ShowPicture(BallSkin image)
    {
        NormalIcon.Fill=Studio.BallImage(image);
        NormalName.ToolTip=image.Normal;
        NormalName.Text=Path.GetFileName(image.Normal);
        PickNormal.Content=L.Text("更换图片");
        Warning.Visibility=Visibility.Collapsed;
        Value=image;
        ApplyBall.IsEnabled=true;
    }

    void Pick(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog {
            Title=L.Text("选择小球图片"),
            Filter=L.Text("小球图片|*.png;*.jpg;*.jpeg;*.webp;*.gif")
        };
        if(dialog.ShowDialog(this)!=true)return;
        try { ShowPicture(BallSkin.Create(dialog.FileName)); }
        catch(Exception ex)
        {
            Warning.Text=L.Text(ex.GetBaseException().Message);
            Warning.Visibility=Visibility.Visible;
            Warning.BringIntoView();
        }
    }

    void Restore(object sender,RoutedEventArgs e)
    {
        Value=null;
        DialogResult=true;
    }

    void Apply(object sender,RoutedEventArgs e)
    {
        if(Value!=null)DialogResult=true;
    }
}
