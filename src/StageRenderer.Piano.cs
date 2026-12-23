using System.Numerics;
using SkiaSharp;
using static System.Math;
using Q=System.Numerics.Quaternion;
using V=System.Numerics.Vector3;

namespace MusicBall;

internal sealed partial class StageRenderer
{
    const int Lacquer=11,Ivories=12,Sharps=13,Gold=15,Fallboard=16,Walnut=17,Inscription=18;
    static readonly V milk=new(.90f,.904f,.896f),warmKey=new(.969f,.968f,.948f),
        blackKey=new(.034f,.032f,.038f),golden=new(.934f,.633f,.182f);
    readonly List<(V Center,V Size)> letters=[];

    // Build the lettering once in local coordinates. Stroke runs are real
    // shallow inlays in the fallboard, so drops occlude them and the keys
    // reflect them even when the camera moves across the piano.
    unsafe void PrepareInscription()
    {
        if(string.IsNullOrWhiteSpace(cfg.Caption))return;
        using var bmp=new SKBitmap(544,92,SKColorType.Alpha8,SKAlphaType.Premul);
        using var font=SKTypeface.FromFamilyName(cfg.Caption.Any(c=>c>255)?"Microsoft YaHei UI":"Arial Black",SKFontStyle.Bold);
        using var ink=new SKPaint{Typeface=font,Color=SKColors.White,IsAntialias=true,TextSize=77,TextAlign=SKTextAlign.Center};
        float width=ink.MeasureText(cfg.Caption);
        if(width>528)ink.TextSize*=528/width;
        using(var canvas=new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawText(cfg.Caption,272,46-(ink.FontMetrics.Ascent+ink.FontMetrics.Descent)*.5f,ink);
            canvas.Flush();
        }
        byte* bytes=(byte*)bmp.GetPixels();
        const float factor=.752f;
        for(int row=0;row<bmp.Height;row++)
        {
            var pixels=bytes+row*bmp.RowBytes;
            for(int x=0;x<bmp.Width;)
            {
                if(pixels[x]<105){x++;continue;}
                int start=x;
                while(x<bmp.Width && pixels[x]>=105)x++;
                letters.Add((new(((start+x)*.5f-272)*factor,139+(45.5f-row)*factor,169.85f),
                    new((x-start)*factor,factor+.035f,1.6f)));
            }
        }
    }

    void Piano(double time)
    {
        // A pearl cabinet on turned brass castors. The open space under
        // the keybed exposes the lyre and staggered floorboards from above.
        void Panel(float x,float y,float z,float w,float h,float depth,V color,int material=Lacquer)
            =>Box(new(x,y,z),new(w,h,depth),Q.Identity,material,color);
        void Axel(V a,V b,float radius,V color,int material=Gold)
        {
            V d=b-a;float length=d.Length();d/=length;
            var q=d.Y<-.99999f?new Q(1,0,0,0):Q.Normalize(new Q(d.Z,0,-d.X,1+d.Y));
            Add(2,(a+b)*.5f,new(2*radius,length,2*radius),q,material,color);
        }
        for(int j=-6;j<13;j++)
        for(int board=-3;board<=2;board++)
        {
            float x=687*board+(j+8)%3*227;
            float tone=.91f+.021f*((j*7+board*13+93)%9);
            var oak=new V(.434f,.293f,.20f)*tone;
            Panel(x,-432,59+j*94,686.5f,18,93.5f,oak,Walnut);
        }

        // Curved stepped lips around the lid, with a recessed gold hinge.
        Panel(0,79,-108,1181,265,498,milk);
        Panel(0,110,141,1160,199,56,milk,Fallboard);
        Panel(0,216,-87,1207,16,542,milk);
        Panel(0,228,-80,1212,12,568,milk);
        Panel(0,235,-80,1204,3,561,milk);
        Panel(0,209,172,1172,4,14,golden,Gold);
        Panel(0,203,175,1176,7,10,milk);
        Panel(0,197,170,1160,1.8f,4,ebony,Black);
        Panel(0,16,173,1132,7,7,new(.56f,.025f,.04f));
        Panel(0,8,172,1136,6,7,new(.276f,.016f,.02f));
        Panel(0,-35,251,1185,10,179,milk*.94f);
        Panel(0,-53,170,1204,38,373,milk);
        Panel(0,-31,347,1196,8,17,milk);
        Panel(0,-74,164,1195,4,373,milk*.7f);
        Panel(0,-78,189,1191,6,320,milk);
        Panel(0,-81,332,1164,2.3f,16,golden,Gold);
        Panel(0,-93,130,1086,26,204,milk*.88f);
        for(int side=-1;side<=1;side+=2)
        {
            Panel(side*584,107,125,28,202,99,milk);
            Panel(side*582,4,254,41,68,167,milk);
            Panel(side*582,42,253,41,9,175,milk);
            Panel(side*582,46,250,40,1.5f,168,golden,Gold);
            Panel(side*582,49,250,41,5,169,milk);
            Panel(side*567,-4,251,6,38,165,blackKey,Black);
            Panel(side*526,212,182,58,4,5,golden,Gold);
            for(int front=0;front<=1;front++)
            {
                float x=side*(front==1?519:490),z=front==1?270:-252;
                Panel(x,-104,z,75,50,82,milk);
                Panel(x,-135,z,66,13,74,milk);
                Panel(x,-146,z,61,7,69,golden,Gold);
                Panel(x,-248,z,52,205,56,milk);
                Panel(x,-353,z,49,10,55,milk);
                Panel(x,-370,z,53,25,57,golden,Gold);
                Panel(x,-383,z,56,6,59,brass,Gold);
                // Brass carriage surrounding the dark rolling tyre.
                Axel(new(x-12,-402,z),new(x+12,-402,z),20.6f,blackKey,Black);
                for(int end=-1;end<=1;end+=2)
                {
                    Panel(x+end*16,-392,z,6,23,32,golden,Gold);
                    Axel(new(x+end*12,-402,z),new(x+end*20,-402,z),16,golden);
                    Axel(new(x+end*20,-402,z),new(x+end*23,-402,z),8,brass);
                }
            }
            // Central pedal lyre and diagonal braces.
            Panel(side*78,-233,168,22,273,41,milk);
            Panel(side*78,-220,169,13,244,44,milk);
            Axel(new(side*78,-339,149),new(side*92,-89,-230),4.3f,golden);
        }
        Panel(0,-114,167,192,25,57,milk);
        Panel(0,-364,176,192,32,77,milk);
        Panel(0,-383,176,201,7,89,golden,Gold);
        Panel(0,-390,180,207,10,97,milk);
        for(int j=-1;j<=1;j++)
        {
            float x=j*38;
            Axel(new(x,-123,164),new(x,-354,164),5.2f,golden);
            Axel(new(x,-348,165),new(x,-379,273),7,golden);
            Box(new(x,-377,270),new(26,9,61),Q.CreateFromAxisAngle(V.UnitX,.09f),Gold,golden);
            Orb(new(x,-379,295),10,Gold,brass,Q.Identity);
        }
        foreach(var run in letters)Box(run.Center,run.Size,Q.Identity,Inscription,new(.028f,.018f,.021f));
        PianoKeys(time);
        Digits(deck!.Offsets[currentGroup]-deck.Offsets[firstGroup]);
    }

    void PianoKeys(double t)
    {
        var keys=deck!.Keys;
        // Each key has its own hinge and polished front. The white key is
        // narrow behind the shoulder so a depressed sharp has clearance.
        for(int k=0;k<keys.Length;k++)
        {
            ref readonly var key=ref keys[k];
            var (energy,press,_)=ActionAt(k,t);
            var tint=VoiceColor(k);
            bool sharp=key.Black;
            bool lit=energy>.065f;
            float h=sharp?14.6f:22;
            var q=Q.CreateFromAxisAngle(V.UnitX,press*(sharp?.062f:.048f));
            V pivot=new(key.Top.X,key.Top.Y,178);
            V plain=sharp?blackKey:warmKey;
            V color=V.Lerp(plain,V.Lerp(tint,V.One,sharp?.12f:.32f),Min(1,energy*1.94f));
            int mat=lit?Lamp:sharp?Sharps:Ivories;
            void Section(float x,float top,float z,float width,float height,float depth)
            {
                var center=pivot+V.Transform(new V(x,top-height*.5f,z+depth*.5f),q);
                Box(center,new(width,height,depth),q,mat,color,energy,tint);
            }
            if(sharp)
            {
                // Top includes the inset ebony cap. Its surface must
                // agree with the same Y used by PitchDeck.Contact.
                Section(0,-.38f,0,key.Width,h-.38f,98);
                Section(0,0,1,key.Width*.88f,.93f,94);
            }
            else
            {
                float left=-key.Width/2,right=key.Width/2;
                if(k>0 && keys[k-1].Black)left=keys[k-1].Top.X-key.Top.X+keys[k-1].Width*.5f+.48f;
                if(k+1<keys.Length && keys[k+1].Black)right=keys[k+1].Top.X-key.Top.X-keys[k+1].Width*.5f-.48f;
                // The shoulders join at the black key tips.
                Section(0,0,98.65f,key.Width,h,57.35f);
                Section((right+left)*.5f,0,0,right-left,h,98.76f);
                Section(0,-.25f,154.6f,key.Width,3.1f,1.98f);
            }
        }
    }
    void Digits(int total)
    {
        ReadOnlySpan<string> digits=[
            "01110100011001110101110011000101110","00100011000010000100001000010001110",
            "01110100010000100010001000100011111","11110000010000101110000010000111110",
            "00010001100101010010111110001000010","11111100001111000001000011000101110",
            "00110010001000011110100011000101110","11111000010001000100010000100001000",
            "01110100011000101110100011000101110","01110100011000101111000010001001100"];
        string s=total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        float y=letters.Count>0?64:96;
        const float spacing=6.65f;
        for(int d=0;d<s.Length;d++)
        {
            string glyph=digits[s[d]-'0'];
            for(int j=0;j<glyph.Length;j++)
            {
                if(glyph[j]!='1')continue;
                V point=new(((d-(s.Length-1)*.5f)*6+j%5-2)*spacing,y+(3-j/5)*spacing,171.25f);
                Orb(point,2.56f,Lamp,new(.595f,.932f,1),Q.Identity);
            }
        }
    }
}
