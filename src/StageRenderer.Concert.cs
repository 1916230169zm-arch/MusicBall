using System.Numerics;
using SkiaSharp;
using static System.Math;
using V=System.Numerics.Vector3;
using Q=System.Numerics.Quaternion;

namespace MusicBall;

internal sealed partial class StageRenderer
{
    static readonly V ivory=new(.893f,.883f,.864f),enamel=new(.963f,.956f,.926f),
        brass=new(.968f,.681f,.287f),ebony=new(.038f,.033f,.058f);
    readonly int[] sounding=new int[88],approaching=new int[88],visibleDrops=new int[88];
    int firstGroup,stopGroup,currentGroup;

    static V Spectrum(float turns)
    {
        // Vibrant jewel tones with a blue-violet midrange.
        float u=turns-MathF.Floor(turns);
        float t=u*6; int i=(int)t;
        ReadOnlySpan<V> colors=[new(.13f,.99f,.55f),new(.09f,.79f,1),new(.26f,.35f,1),
            new(.84f,.18f,1),new(1,.23f,.35f),new(1,.72f,.14f),new(.13f,.99f,.55f)];
        return V.Lerp(colors[i],colors[i+1],t-i);
    }

    V VoiceColor(int key)=>deck!.Piano?Spectrum(.01f+(key-11)*.0146f):Spectrum(.06f+key*.071f);
    double ReleaseSpan=>deck!.Release+(deck.Piano?TrailLength/deck.Travel:0);
    void SetPerformanceRange()
    {
        shots.Clear();
        var plan=deck!.Plan;
        firstGroup=plan.Segment(BitDecrement(begin));
        stopGroup=plan.Segment(BitDecrement(cut));
        Finish=stopGroup<=firstGroup?cut:Max(cut,plan.Legs[stopGroup-1].End+ReleaseSpan);
    }

    // Rebuild active notes from a bounded window even on a reverse seek.
    // Never arm keys before the selected cut or reveal the next clip.
    void Concert(double time)
    {
        var score=deck!;
        var plan=score.Plan;
        currentGroup=Clamp(plan.Segment(time),firstGroup,stopGroup);
        int from=score.Offsets[Clamp(plan.Segment(time-Max(1.68,ReleaseSpan)),firstGroup,stopGroup)];
        int to=score.Offsets[Clamp(plan.Segment(time+score.Approach),firstGroup,stopGroup)];
        Array.Fill(sounding,-1);Array.Fill(approaching,-1);Array.Clear(visibleDrops);
        for(int i=from;i<to;i++)
        {
            ref readonly var d=ref score.Drops[i];
            if(d.At<=time)sounding[d.Key]=i;
            else if(approaching[d.Key]<0)approaching[d.Key]=i;
        }
        altitude=0;
        float phase=(float)(.24*time+(cfg.Seed%307)*.382);
        V focus;
        if(score.Piano)
        {
            focus=StageCamera(time,out eye,out focal);
            // Preserve the framing at the focus plane across all depths.
            focal/=V.Distance(focus,eye);
        }
        else
        {
            focus=new(0,12,173);
            eye=focus+new V(154*MathF.Sin(phase),110+65*MathF.Sin(.8f*phase),1510);
            focal=(float)(1440*cfg.Zoom);
        }
        forward=V.Normalize(focus-eye);
        right=V.Normalize(V.Cross(forward,V.UnitY));up=V.Cross(right,forward);
        if(score.Piano)
        {
            // Roll in the image plane instead of sweeping in azimuth.
            // Notes on different depth rows keep their own screen lanes.
            var (s,c)=MathF.SinCos(roll);
            (right,up)=(c*right+s*up,c*up-s*right);
        }
        camera[0]=new(eye,focal);camera[1]=new(right,cfg.Stage);
        camera[2]=new(up,0);camera[3]=new(forward,cfg.Backdrop);
        WallPanels();
        if(score.Piano)Piano(time);
        else Chimes(time);
        int split=score.Offsets[currentGroup];
        for(int i=split-1;i>=from;i--)Striker(i,time);
        Array.Clear(visibleDrops);
        for(int i=split;i<to;i++)Striker(i,time);
        if(score.Piano)FinishRain();
    }

    void Striker(int index,double t)
    {
        ref readonly var d=ref deck!.Drops[index];
        if(deck.Piano){PianoDrop(index,d,t);return;}
        float age=(float)(t-d.At);
        if(age>.95 || visibleDrops[d.Key]>=20)return;
        V p=deck.Position(d,t);
        if(p.Y< -842 || p.Y>900)return;
        visibleDrops[d.Key]++;
        V color=VoiceColor(d.Key);
        float energy=age>=0?MathF.Exp(-age*12)*d.Strength:0;
        Orb(p,d.Radius,Paint,color,Q.Identity,energy,color);
        // Delicate glints trailing the ascending glass clapper.
        for(int i=1;i<=5;i++)
        {
            var point=deck.Position(d,t-.018*i);
            Orb(point,Max(.6f,3-i*.45f),Lamp,color*(1-.135f*i),Q.Identity);
        }
    }

    // Press and release use the most recent attack and next attack on
    // this individual key. Repetitions have returned to rest at contact.
    (float Energy,float Press,double Age) ActionAt(int k,double t)
    {
        int prev=sounding[k],next=approaching[k];
        double gap=next<0?2:Max(0,deck!.Drops[next].At-t);
        float anticipation=cfg.EarlyColor?(float)Clamp((.18-gap)*2.8,0,.48):0;
        if(prev<0)return (anticipation,0,10);
        var hit=deck!.Drops[prev];
        double age=t-hit.At;
        float energy=(float)((.66+.34*hit.Strength)*Exp(-age*3.6-Max(0,age-hit.Hold)*9));
        float pressure=(float)(Clamp(age/.042,0,1)*Clamp((hit.Hold+.108-age)/.108,0,1)*Clamp(gap/.042,0,1));
        return (Max(energy,anticipation),pressure*pressure*(3-2*pressure),age);
    }

    void ConcertLabels(SKCanvas g,SKPaint pen,double t)
    {
        if(words==null || deck==null)return;
        pen.TextAlign=SKTextAlign.Center;
        for(int group=Max(firstGroup,currentGroup-4);group<currentGroup;group++)
        {
            string text=words[group];
            float age=(float)(t-deck.Plan.Legs[group].End);
            if(text.Length==0 || age>.72f)continue;
            var note=deck!.Drops[deck.Offsets[group]];
            var point=Project(deck.Keys[note.Key].Top,out float scale);
            float x=point.X,y=point.Y-(40+95*age)*scale;
            pen.TextSize=32*scale;
            byte alpha=(byte)(255*Min(1,(.72f-age)*4));
            pen.Style=SKPaintStyle.Stroke;pen.StrokeWidth=4;pen.StrokeJoin=SKStrokeJoin.Round;
            pen.Color=new(24,20,47,alpha);g.DrawText(text,x,y,pen);
            pen.Style=SKPaintStyle.Fill;
            pen.Color=new(255,250,237,alpha);g.DrawText(text,x,y,pen);
        }
        pen.TextAlign=SKTextAlign.Left;
    }
}
