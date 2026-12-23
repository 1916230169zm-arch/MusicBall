using L = MusicBall.Localize;
using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace MusicBall;

public partial class Studio
{
    const string MediaFiles="*.mp3;*.wav;*.flac;*.m4a;*.ogg;*.aac;*.opus;*.wma;*.mp4;*.mkv;*.mov;*.webm;*.avi;*.aiff;*.aif;*.ape;*.m4v";
    const string MidiFiles="*.mid;*.midi;*.rmi";
    static string MusicFilter=>L.Text("音乐、MIDI 与视频|")+MidiFiles+";"+MediaFiles+
        L.Text("|音频与视频|")+MediaFiles+L.Text("|MIDI 原谱|")+MidiFiles+L.Text("|所有文件|*.*");
    static string OneFile=>L.Text("主界面一次导入一个文件，多份素材请在时间线中添加。");
    string? dragPath;
    bool CanImport=>job==null && !Cutting && !dragging && Curtain.Visibility!=Visibility.Visible;

    void ShowSource(Track music)
    {
        if(music.Source==null){DemoMark.Text=L.Text("内置示例");return;}
        var kind=Path.GetExtension(music.Source).TrimStart('.').ToUpperInvariant();
        if(kind.Length is 0 or >6)kind=music.Native?"MIDI":L.Text("音视频");
        DemoMark.Text=music.Native?L.Text("MIDI · 原谱直读"):kind+(music.Notes==null?L.Text(" · 原声"):L.Text(" · 音频转写"));
    }

    async void Choose(object sender,RoutedEventArgs e)
    {
        if(!CanImport)return;
        Pause();
        var dialog=new OpenFileDialog {
            Title=sender==MidiDrop?L.Text("选择 MIDI 原谱"):sender==MediaDrop?L.Text("选择音频或带音轨的视频"):L.Text("选择 MIDI、音频或视频"),
            Filter=MusicFilter,
            FilterIndex=sender==MidiDrop?3:sender==MediaDrop?2:1
        };
        if(dialog.ShowDialog(this)==true)await Import(dialog.FileName);
    }

    // Listen on the tunnelling route so a waveform, a textbox or a child
    // button cannot swallow an Explorer file drop. The timeline still owns
    // its normal library, insertion and built-in material gestures.
    static string[] DragPaths(DragEventArgs e)
    {
        try { return e.Data.GetData(DataFormats.FileDrop) as string[] ?? []; }
        catch(ExternalException) { return []; }
        catch(NotSupportedException) { return []; }
    }

    void ClearDropHint()
    {
        dragPath=null;
        if(WallDrop.Tag!=null)WallAction.Text=CustomWall==null?L.Text("图片 / 视频"):L.Text("更换素材");
        WallDrop.Tag=null;
        MidiDrop.Tag=MediaDrop.Tag=null;
        DropHint.Text=L.Text("拖入文件或点击导入   ·   Ctrl + O");
    }
    bool IsWallDrop(string path,DragEventArgs e)=>WallMedia.Picture(path) ||
        (WallMedia.Accepts(path) && WallBar.IsVisible &&
            new Rect(WallBar.RenderSize).Contains(e.GetPosition(WallBar)) &&
            new Rect(Scroll.RenderSize).Contains(e.GetPosition(Scroll)));
    void OnDragLeave(object sender,DragEventArgs e)
    {
        if(!Cutting)ClearDropHint();
    }
    void OnDrag(object sender,DragEventArgs e)
    {
        if(Cutting && MaterialOver(e))return;
        e.Handled=true;
        e.Effects=DragDropEffects.None;
        if(!CanImport){ClearDropHint();return;}
        var files=DragPaths(e);
        if(files.Length!=1)
        {
            ClearDropHint();
            if(files.Length>1)DropHint.Text=L.Text("请单独拖入一个文件");
            return;
        }
        var path=files[0];
        bool wall=IsWallDrop(path,e);
        if(path!=dragPath || wall!=(WallDrop.Tag!=null))
        {
            ClearDropHint();
            if(!File.Exists(path)){DropHint.Text=L.Text("请拖入文件，不能拖入文件夹");return;}
            dragPath=path;
            if(wall)
            {
                WallDrop.Tag="Dragging";
                WallAction.Text=L.Text("松开设背景");
                DropHint.Text=WallMedia.Picture(path)?L.Text("松开设为背景图片"):L.Text("松开设为静音视频背景");
            }
            else
            {
                bool midi=Track.IsMidi(path);
                (midi?MidiDrop:MediaDrop).Tag="Dragging";
                DropHint.Text=midi?L.Text("松开以直读 MIDI 原谱"):WallMedia.Accepts(path)?
                    L.Text("松开导入配乐 · 视频背景请拖到背景墙"):L.Text("松开以导入音视频");
            }
        }
        e.Effects=e.AllowedEffects&DragDropEffects.Copy;
    }
    async void OnDrop(object sender,DragEventArgs e)
    {
        e.Handled=true;
        ClearDropHint();
        if(job==null && Cutting){await DropMaterial(e);return;}
        e.Effects=DragDropEffects.None;
        if(!CanImport)return;
        var files=DragPaths(e);
        if(files.Length>1){Inform(OneFile);return;}
        if(files.Length==0)return;
        if(!File.Exists(files[0])){Inform(L.Text("无法读取文件，请确认文件仍可用。"));return;}
        e.Effects=e.AllowedEffects&DragDropEffects.Copy;
        if(e.Effects!=DragDropEffects.Copy)return;
        if(IsWallDrop(files[0],e))await LoadWallAsync(files[0]);
        else await Import(files[0]);
    }
}
