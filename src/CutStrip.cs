using L = MusicBall.Localize;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static System.Math;

namespace MusicBall;

// The ruler scrubs; dragging a clip body moves the whole clip. Dragging one
// of the selected clip's two handles trims it. The model changes on release.
public sealed class CutStrip : FrameworkElement
{
    public Action<int,double>? SeekRequested;
    public Action<int,int>? Moved;
    public Action<int,double,double>? Trimmed;
    public Action<double>? Zoom;
    public ScrollViewer? Viewport;
    Timeline? project;
    DrawingGroup? drawing;
    int selected, held, gap;
    double play, down, dragX;
    enum Drag { None, Scrub, Press, Move, Left, Right }
    Drag drag;
    const double Edge=13, Top=32;
    double Bottom=>ActualHeight-7;
    double Length=>project?.Music.Duration??1;
    double Scale=>Max(1,ActualWidth-Edge*2)/Length;
    public double XAt(double s)=>Edge+s*Scale;
    public double At(double x)=>Clamp((x-Edge)/Scale,0,Length);
    public int IndexAt(double s)
    {
        if(project==null) return 0;
        var list=project.Clips;
        int l=0,r=list.Length-1;
        while(l<r){int m=(l+r)/2;if(s>=list[m].End)l=m+1;else r=m;}
        return l;
    }
    public void Load(Timeline value,int index,double at)
    {
        if(!ReferenceEquals(value,project)) CancelDrag();
        if(!ReferenceEquals(value,project) || selected!=index) drawing=null;
        project=value;selected=index;play=at;InvalidateVisual();
    }
    public void CancelDrag()
    {
        drag=Drag.None;held=gap=0;
        if(IsMouseCaptured)ReleaseMouseCapture();
        InvalidateVisual();
    }
    public void Clear(){CancelDrag();drawing=null;project=null;selected=0;play=0;InvalidateVisual();}
    public void Head(double s,bool follow)
    {
        play=s;
        if(follow && Viewport!=null)
        {
            double x=XAt(s),left=Viewport.HorizontalOffset,w=Viewport.ViewportWidth;
            if(x<left+4 || x>left+w-4) Viewport.ScrollToHorizontalOffset(Max(0,x-w*.15));
        }
        InvalidateVisual();
    }
    static SolidColorBrush B(uint c)
    {
        var b=new SolidColorBrush(Color.FromRgb((byte)(c>>16),(byte)(c>>8),(byte)c)); b.Freeze();return b;
    }
    static readonly Brush[] Fill=[B(0x443a82),B(0x116558),B(0x18587f),B(0x864278),B(0x774126)];
    static readonly Brush[] Roll=[B(0xc7baff),B(0x60f2c6),B(0x91d8ff),B(0xffbbec),B(0xffc691)];
    static readonly Brush Text=B(0xf2f1ff),Gray=B(0xafacc9),Gold=B(0xffc278),Mint=B(0x72ffe2),Ink=B(0x181722);
    static readonly Typeface Face=new("Segoe UI, Microsoft YaHei UI");
    static readonly Pen Outline=new(Brushes.White,2), Marker=new(Gold,1.65);
    public static string Clock(double t)
    {
        long ms=(long)Round(t*1000);return $"{ms/60000:00}:{ms/1000%60:00}.{ms%1000:000}";
    }
    void Label(DrawingContext g,string s,double x,double y,double size,Brush color,double w=999)
    {
        if(w<9) return;
        var text=new FormattedText(s,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,Face,size,color,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        text.MaxTextWidth=w;text.MaxLineCount=1;text.Trimming=TextTrimming.CharacterEllipsis;
        g.DrawText(text,new Point(x,y));
    }
    protected override void OnRenderSizeChanged(SizeChangedInfo info){base.OnRenderSizeChanged(info);CancelDrag();drawing=null;InvalidateVisual();}
    void BackgroundLayer(DrawingContext g)
    {
        if(project==null) return;
        double width=ActualWidth;
        var interval=new double[]{.025,.05,.1,.2,.25,.5,1,2,5,10,15,30,60,120,300,600,1200,1800,3600}.FirstOrDefault(k=>k*Scale>=74,3600);
        for(int i=0;i*interval/5<=Length;i++)
        {
            double time=i*interval/5,x=XAt(time);
            if(i%5==0 && width-x>42)
            {
                var label=Clock(time);
                Label(g,interval>=1?label[..label.IndexOf('.')]:label,x,0,11,Gray);
            }
            g.DrawRectangle(Gray,null,new Rect(x,Top-(i%5==0?10:6),1,i%5==0?7:3));
        }
        int p=0;
        var notes=project.Music.Notes;
        int lowest=notes.Min(n=>n.Pitch),highest=notes.Max(n=>n.Pitch);
        for(int i=0;i<project.Clips.Length;i++)
        {
            var item=project.Clips[i];
            double x=XAt(item.Start),r=XAt(item.End),w=Max(.5,r-x-2);
            int style=Clamp(item.Color,0,Fill.Length-1);
            g.DrawRoundedRectangle(Fill[style],null,new Rect(x+1,Top,w,Bottom-Top),4,4);
            if(w>32)
            {
                string title=w<78?$"{i+1}":$"{i+1}   {item.Name}";
                double durationWidth=w>148?68:0;
                Label(g,title,x+10,Top+4,12,Text,w-durationWidth-16);
                if(durationWidth>0) Label(g,$"{item.Duration:0.##} s",r-durationWidth,Top+4,12,Roll[style],durationWidth-10);
            }
            var data=new StreamGeometry {FillRule=FillRule.Nonzero};
            using(var pen=data.Open())
            {
                while(p<notes.Length && notes[p].Start<item.End)
                {
                    var note=notes[p++];
                    double a=Min(r-1,Max(x+2,XAt(note.Start))), b=Min(r-1,Max(a+1.5,XAt(note.End)-.5));
                    if(b<=a) continue;
                    double y=Top+27+Max(1,Bottom-Top-36)*(highest-note.Pitch+1)/(highest-lowest+2);
                    double h=1.4+note.Velocity/64.0;
                    pen.BeginFigure(new(a,y),true,true);
                    pen.LineTo(new(b,y),false,false);pen.LineTo(new(b,y+h),false,false);pen.LineTo(new(a,y+h),false,false);
                }
            }
            data.Freeze();g.DrawGeometry(Roll[style],null,data);
        }
        var sel=project.Clips[selected];
        double start=XAt(sel.Start),finish=XAt(sel.End);
        g.DrawRoundedRectangle(null,Outline,new Rect(start+1,Top,Max(.5,finish-start-2),Bottom-Top),4,4);
        if(finish-start>25)
        {
            foreach(double a in new[]{start,finish-7})
            {
                g.DrawRoundedRectangle(Text,null,new Rect(a,Top,7,Bottom-Top),3,3);
                g.DrawRoundedRectangle(Ink,null,new Rect(a+2.8,(Bottom+Top)/2-7,1.6,14),1,1);
            }
        }
    }
    protected override void OnRender(DrawingContext g)
    {
        g.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
        if(project==null || Bottom<Top+25 || ActualWidth<30) return;
        if(drawing==null)
        {
            drawing=new DrawingGroup();
            using(var dc=drawing.Open()) BackgroundLayer(dc);
            drawing.Freeze();
        }
        g.DrawDrawing(drawing);
        double x=XAt(play);
        g.DrawLine(Marker,new Point(x,17),new Point(x,Bottom+6));
        g.DrawRoundedRectangle(Gold,null,new Rect(x-5,14,10,10),3,3);
        if(held>=project.Clips.Length)return;
        if(drag==Drag.Move)
        {
            var picked=project.Clips[held];
            double left=XAt(picked.Start),w=Max(1,XAt(picked.End)-left);
            g.DrawRectangle(new SolidColorBrush(Color.FromArgb(150,17,16,25)),null,new Rect(left,Top,w,Bottom-Top));
            double insert=gap==project.Clips.Length?XAt(Length):XAt(project.Clips[gap].Start);
            g.DrawRoundedRectangle(Mint,null,new Rect(insert-2,Top-7,4,Bottom-Top+14),2,2);
            double px=Clamp(dragX-55,0,Max(0,ActualWidth-124));
            g.DrawRoundedRectangle(Mint,null,new Rect(px,Top+11,122,29),6,6);
            Label(g,L.Format("移动片段 {0}", held+1),px+12,Top+16,13,Ink,101);
        }
        else if(drag is Drag.Left or Drag.Right)
        {
            var sel=project.Clips[held];
            double a=XAt(sel.Start),b=XAt(sel.End);
            var left=drag==Drag.Left;
            g.DrawRectangle(new SolidColorBrush(Color.FromArgb(164,12,12,19)),null,
                new Rect(left?a:dragX,Top,Max(0,left?dragX-a:b-dragX),Bottom-Top));
            g.DrawRectangle(Mint,null,new Rect(dragX-1,Top-4,2,Bottom-Top+8));
            Label(g,Clock(At(dragX)),Clamp(dragX-41,0,ActualWidth-90),Top+5,13,Mint);
        }
    }
    Drag Hit(Point p)
    {
        if(project==null || p.Y<Top || p.Y>Bottom) return Drag.Scrub;
        var sel=project.Clips[selected];double a=XAt(sel.Start),b=XAt(sel.End);
        if(b-a>25)
        {
            if(Abs(p.X-a)<7.5) return Drag.Left;
            if(Abs(p.X-b)<7.5) return Drag.Right;
        }
        return Drag.Press;
    }
    public CutStrip() {Focusable=true;ClipToBounds=true;}
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if(project==null) return;
        Focus();var p=e.GetPosition(this);down=dragX=p.X;
        drag=Hit(p);
        held=drag is Drag.Left or Drag.Right?selected:IndexAt(At(p.X));
        CaptureMouse();
        if(drag is Drag.Scrub or Drag.Press) SeekRequested?.Invoke(held,At(p.X));
        else SeekRequested?.Invoke(held,play);
        e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(project==null)return;
        var p=e.GetPosition(this);
        if(!IsMouseCaptured)
        {
            Cursor=Hit(p) switch { Drag.Left or Drag.Right=>Cursors.SizeWE,Drag.Press=>Cursors.Hand,_=>Cursors.IBeam};
            return;
        }
        if(drag==Drag.Press && Abs(p.X-down)>5) drag=Drag.Move;
        dragX=p.X;
        if(drag==Drag.Scrub) SeekRequested?.Invoke(IndexAt(At(p.X)),At(p.X));
        else if(drag==Drag.Move)
        {
            int i=IndexAt(At(p.X));
            var b=project.Clips[i];gap=At(p.X)<(b.Start+b.End)/2?i:i+1;
        }
        else if(drag is Drag.Left or Drag.Right)
        {
            var b=project.Clips[held];double a=XAt(b.Start),z=XAt(b.End);
            if(z-a<=4){CancelDrag();return;}
            dragX=drag==Drag.Left?Clamp(p.X,a,z-3):Clamp(p.X,a+3,z);
        }
        if(Viewport!=null)
        {
            double dx=p.X-Viewport.HorizontalOffset;
            if(dx<12)Viewport.ScrollToHorizontalOffset(Viewport.HorizontalOffset-18);
            else if(dx>Viewport.ViewportWidth-12)Viewport.ScrollToHorizontalOffset(Viewport.HorizontalOffset+18);
        }
        InvalidateVisual();
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if(project==null || !IsMouseCaptured)return;
        var op=drag;drag=Drag.None;ReleaseMouseCapture();
        if(op==Drag.Move) Moved?.Invoke(held,gap);
        if((op is Drag.Left or Drag.Right) && Abs(dragX-down)>3)
        {
            var b=project.Clips[held];
            Trimmed?.Invoke(held,op==Drag.Left?At(dragX):b.Start,op==Drag.Right?At(dragX):b.End);
        }
        e.Handled=true;InvalidateVisual();
    }
    protected override void OnLostMouseCapture(MouseEventArgs e){drag=Drag.None;InvalidateVisual();}
    protected override void OnMouseWheel(MouseWheelEventArgs e){if(drag==Drag.None)Zoom?.Invoke(e.Delta>0?1.45:1/1.45);e.Handled=true;}
}
