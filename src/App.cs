using System.Globalization;
using System.IO;
using System.Windows;

namespace MusicBall;

public static class App
{
    static readonly HashSet<string> Options = [
        "--width", "--fps", "--density", "--speed", "--theme", "--seed", "--caption", "--offset",
        "--stage", "--wall", "--lyrics", "--text", "--zoom", "--ball", "--background", "--brightness",
        "--fit", "--loop", "--bg-start", "--anchor", "--camera", "--rain", "--ending", "--early-color",
        "--voice", "--mode", "--sound", "--power", "--intro", "--intro-bpm", "--insert", "--at",
        "--bpm", "--patch", "--local-power", "--start", "--duration"
    ];

    [STAThread]
    public static int Main(string[] args)
    {
        if(args.Length>=1 && args[0] is "--render" or "--midi")
        {
            Console.OutputEncoding=new System.Text.UTF8Encoding(false);
            try { Batch(args).GetAwaiter().GetResult(); return 0; }
            catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; }
        }
        if(args.Length>0 && args[0].StartsWith("--",StringComparison.Ordinal) && args[0]!="--neon-preview")
        {
            Console.OutputEncoding=new System.Text.UTF8Encoding(false);
            Console.Error.WriteLine($"不支持的命令 {args[0]}，可使用 --render、--midi 或 --neon-preview。");
            return 1;
        }
        var app=new Application();
        try
        {
            if(args.Length>0 && args[0]=="--neon-preview")
            {
                if(args.Length is not (5 or 6 or 7) || !Track.IsMidi(args[1]) ||
                    !double.TryParse(args[3],NumberStyles.Float,CultureInfo.InvariantCulture,out double light) ||
                    !double.TryParse(args[4],NumberStyles.Float,CultureInfo.InvariantCulture,out double time) ||
                    !double.IsFinite(light) || !double.IsFinite(time))
                    throw new ArgumentException("请提供 --neon-preview 乐谱.mid 背景文件 亮度 起始秒数 [镜头倍率] [小球图片]");
                var window=new Studio(Path.GetFullPath(args[1]));
                window.PrepareNeonExample(Path.GetFullPath(args[2]),light,time);
                if(args.Length>=6)
                {
                    if(!double.TryParse(args[5],NumberStyles.Float,CultureInfo.InvariantCulture,out double zoom) ||
                        !double.IsFinite(zoom))throw new ArgumentException("请输入有效的镜头倍率。");
                    window.CameraZoom.Value=Math.Clamp(zoom,.8,1.2)*100;
                }
                if(args.Length==7)window.PrepareBall(BallSkin.Create(args[6]));
                return app.Run(window);
            }
            return app.Run(new Studio(args.FirstOrDefault()));
        }
        catch(Exception ex) { MessageBox.Show(ex.GetBaseException().Message,"音跃",MessageBoxButton.OK,MessageBoxImage.Error); return 1; }
    }

    static async Task Batch(string[] args)
    {
        bool midi=args[0]=="--midi";
        if(args.Length<3 || args.Length%2==0) throw new ArgumentException("用法：--render 输入文件或--demo 输出.mp4  或  --midi 输入文件 输出.mid");
        if(File.Exists(args[2])) throw new IOException("输出文件已存在，请换一个文件名。");
        if(midi ? Path.GetExtension(args[2]).ToLowerInvariant() is not (".mid" or ".midi") :
            !args[2].EndsWith(".mp4",StringComparison.OrdinalIgnoreCase))
            throw new IOException(midi?"输出文件名应以 .mid 结尾。":"输出文件名应以 .mp4 结尾。");
        var opt=new Dictionary<string,string>();
        for(int i=3;i<args.Length;i+=2)
        {
            if(!Options.Contains(args[i]))throw new ArgumentException($"不支持的参数 {args[i]}。");
            if(!opt.TryAdd(args[i],args[i+1]))throw new ArgumentException($"参数重复 {args[i]}。");
        }
        double Num(string key,double def)
        {
            if(!opt.TryGetValue("--"+key,out var value))return def;
            if(double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n))return n;
            throw new ArgumentException($"--{key} 需要有限数值。");
        }
        int width=(int)Num("width",720), fps=(int)Num("fps",30);
        if(width is not (720 or 1080) || fps is not (30 or 60)) throw new ArgumentException("宽度选 720 或 1080，帧率选 30 或 60。");
        var cfg=new Settings(Math.Clamp(Num("density",.5),0,1),
            Math.Clamp(Num("speed",1),.65,1.5), (int)Num("theme",0),(int)Num("seed",15),
            opt.GetValueOrDefault("--caption","听歌识曲"),Math.Clamp(Num("offset",0),-300,300)/1000);
        int stage=opt.GetValueOrDefault("--stage","2d").ToLowerInvariant() switch
        {
            "2d"=>0, "duet" or "3d"=>1, "glass"=>2,
            "neon"=>3,"piano"=>4,"chimes"=>5,"orbit"=>0,
            _=>throw new ArgumentException("场景支持 2d / orbit / duet / glass / neon / piano / chimes")
        };
        if(opt.GetValueOrDefault("--stage","").Equals("orbit",StringComparison.OrdinalIgnoreCase))
            cfg=cfg with {Theme=4};
        int wall=opt.GetValueOrDefault("--wall","auto").ToLowerInvariant() switch
        {
            "auto" or "0"=>0,"night" or "1"=>1,"sky" or "2"=>2,"wood" or "3"=>3,
            "aurora" or "4"=>4,"marble" or "5"=>5,"slate" or "6"=>6,
            _=>throw new ArgumentException("背景墙支持 auto / night / sky / wood / aurora / marble / slate")
        };
        string words=opt.TryGetValue("--lyrics",out var path)?LyricMap.ReadFile(path):opt.GetValueOrDefault("--text","");
        cfg=cfg with { Stage=stage, Wall=wall, Words=words, Zoom=Math.Clamp(Num("zoom",1),.8,1.2) };
        if(!midi && opt.TryGetValue("--ball",out var face))
        {
            if(stage>3)throw new ArgumentException("自定义小球适用于 2D、机械双奏、水晶琴诗和霓虹夜曲。");
            cfg=cfg with { Ball=BallSkin.Create(face) };
        }
        if(!midi && opt.TryGetValue("--background",out var file))
        {
            var asset=await WallMedia.OpenAsync(file,CancellationToken.None);
            cfg=cfg with {Background=asset with {
                Light=Math.Clamp(Num("brightness",.7),0,1),
                Contain=opt.GetValueOrDefault("--fit","cover") switch {
                    "cover"=>false,"contain"=>true,_=>throw new ArgumentException("背景取景请选择 cover 或 contain。")
                },
                Loop=opt.GetValueOrDefault("--loop","on") switch {
                    "on"=>true,"off"=>false,_=>throw new ArgumentException("背景循环请选择 on 或 off。")
                },
                InPoint=asset.Movie?Math.Clamp(Num("bg-start",0),0,(asset.Frames-1)/(double)asset.Fps):0,
                Anchor=Math.Clamp(Num("anchor",.5),0,1)
            }};
        }
        cfg=cfg with {
            PianoCamera=opt.GetValueOrDefault("--camera","auto").ToLowerInvariant() switch {
                "auto" or "0"=>0,"side" or "1"=>1,"overhead" or "2"=>2,"front" or "3"=>3,
                _=>throw new ArgumentException("钢琴机位支持 auto / side / overhead / front")
            },
            Rain=opt.GetValueOrDefault("--rain","dense").ToLowerInvariant() switch {
                "score" or "0"=>0,"dense" or "1"=>1,"cascade" or "2"=>2,
                _=>throw new ArgumentException("钢琴雨球量支持 score / dense / cascade")
            }
        };
        cfg=cfg with { CatchBall=opt.GetValueOrDefault("--ending","net") switch {
            "net"=>true,"fall"=>false,_=>throw new ArgumentException("结尾可选 net 或 fall")
        }};
        if(cfg.Caption=="-" || (stage!=0 || cfg.Theme==4) && !opt.ContainsKey("--caption")) cfg=cfg with {Caption=""};
        cfg=cfg with { EarlyColor=opt.GetValueOrDefault("--early-color","off")=="on" };
        int program=opt.GetValueOrDefault("--voice",stage==4?"piano":"box").ToLowerInvariant() switch
        {
            "box"=>10,"piano"=>0,"bells"=>9,"vibes"=>11,"xylophone"=>13,"guitar"=>24,
            _=>throw new ArgumentException("音色支持 box / piano / bells / vibes / xylophone / guitar")
        };
        var mode=opt.GetValueOrDefault("--mode",stage is 4 or 5?"full":midi || opt.ContainsKey("--voice") || opt.ContainsKey("--power") || opt.ContainsKey("--insert") || opt.ContainsKey("--intro") ?"melody":"original") switch
        {
            "melody"=>Arrangement.Melody, "full"=>Arrangement.Full, "original"=>Arrangement.Original,
            _=>throw new ArgumentException("模式支持 original / melody / full")
        };
        using var track=await Track.LoadAsync(args[1]=="--demo"?null:args[1],CancellationToken.None,mode,program);
        track.UseSource=opt.GetValueOrDefault("--sound","synth")=="original";
        if(mode!=Arrangement.Original && track.Notes==null) throw new InvalidDataException("没有识别到有效的 MIDI 音符。");
        if(opt.TryGetValue("--intro",out var roll))
        {
            if(track.BaseScore==null || !track.CollisionAudio || roll is not ("roll" or "lead"))
                throw new ArgumentException("片头请用 --intro roll 或 --intro lead，并选择乐器。");
            var clip=RollIntro.Create(roll=="lead",(int)Num("intro-bpm",128));
            var project=Timeline.Open(track.BaseScore,track.LastEdit,track.Name)
                .Insert(0,0,clip,InsertMode.Insert,1,-2,0,"双排快弹",1);
            await track.CommitAsync(new Edit(project.Music,0,clip.Duration,"双排快弹"){Clips=project.Clips},CancellationToken.None);
        }
        if(opt.TryGetValue("--insert",out var phrase))
        {
            if(track.BaseScore==null || !track.CollisionAudio) throw new ArgumentException("请使用 MIDI 演奏音色，再插入乐句。");
            double at=Num("at",track.Duration);
            var clip=Phrases.Parse(phrase,(int)Num("bpm",120));
            int instrument=(int)Num("patch",-1);
            if(instrument is not (-1 or 0 or 9 or 10 or 11 or 13 or 24)) throw new ArgumentException("无效的局部音色。");
            var project=Timeline.Open(track.BaseScore,track.LastEdit,track.Name).Insert(at,at,clip,InsertMode.Insert,
                Math.Clamp(Num("local-power",1),.2,1.8),instrument,0,"自定义乐句",3);
            await track.CommitAsync(new Edit(project.Music,at,at+clip.Duration,"自定义乐句"){Clips=project.Clips},CancellationToken.None);
        }
        track.SetPower(Num("power",1));
        var route=new Route(track.Data,cfg,track.Notes);
        var start=Math.Clamp(Num("start",0),0,track.Duration);
        // Keep the exact end-of-track timestamp on a complete export.
        // Rounding a repeating tempo fraction can turn it into a slice.
        var end=opt.ContainsKey("--duration")
            ? Math.Clamp(Math.Round(start+Num("duration",0),10),start,track.Duration)
            : track.Duration;
        if(track.Duration-end<1e-9)end=track.Duration;
        Console.WriteLine($"{track.Name} {track.Duration:F3}s  {route.CountIn(start,end)} hits  {track.Mode}");
        if(midi)
        {
            track.SaveScore(args[2],start,end);
            Console.WriteLine($"已保存 {route.CountIn(start,end)} 个起音");
            return;
        }
        int shown=-1;
        await track.RenderAsync(args[2],route,cfg,width,fps,start,end,p=>{
            int pc=(int)(p*10); if(pc>shown) { shown=pc; Console.WriteLine($"{pc*10}%"); }
        },CancellationToken.None);
    }
}
