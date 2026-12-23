using L = MusicBall.Localize;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;

namespace MusicBall;

public partial class WordEditor : Window
{
    public string Text=>Body.Text.Trim();
    readonly double[] hits;
    public string[] Labels {get;private set;}=[];
    public WordEditor(string current,double[] contacts)
    {
        hits=contacts;
        InitializeComponent();
        L.Capture(this)();
        Body.Text=current;
        Update();
        Loaded+=(_,_)=>Body.Focus();
    }
    void LoadWords(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog {Title=L.Text("导入琴键歌词"),Filter=L.Text("歌词与文字|*.lrc;*.txt|全部文件|*.*")};
        if(dialog.ShowDialog(this)!=true)return;
        try {Body.Text=LyricMap.ReadFile(dialog.FileName);}
        catch(Exception ex){MessageBox.Show(this,L.Text(ex.Message),L.Text("歌词读取失败"),MessageBoxButton.OK,MessageBoxImage.Information);}
    }
    void ClearWords(object sender,RoutedEventArgs e)=>Body.Clear();
    void Changed(object sender,TextChangedEventArgs e){if(IsInitialized)Update();}
    void Update()
    {
        Prompt.Visibility=Body.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        Stats.Text=Body.Text.Length==0?L.Text("留空即可隐藏琴键文字。"):L.Format("{0:N0} 个字符   ·   超出可用琴键的文字会省略。", Body.Text.Length);
    }
    void Apply(object sender,RoutedEventArgs e)
    {
        try
        {
            // Validate before committing. Even a silent track may acquire
            // new hits when the arrangement is edited later.
            Labels=LyricMap.Align(Text,hits.Length==0?[0]:hits);
            DialogResult=true;
        }
        catch(FormatException ex)
        {
            Stats.Text=L.Text(ex.Message);
            Body.Focus();
        }
    }
}
