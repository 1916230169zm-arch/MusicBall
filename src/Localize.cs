// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace MusicBall;

// Canonical keys are the Chinese interface strings. The locale is a UI
// preference only: number parsing, music data and resource IDs do not change.
internal static class Localize
{
    static readonly string[] Languages = ["zh", "ja", "en"];
    static readonly string DirectoryName = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MusicBall");
    static readonly string FileName = Path.Combine(DirectoryName, "language.txt");
    internal static int Index { get; private set; } = ReadPreference();

    static int ReadPreference()
    {
        try
        {
            if (File.Exists(FileName))
            {
                var saved = Array.IndexOf(Languages, File.ReadAllText(FileName).Trim());
                if (saved >= 0) return saved;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return Array.IndexOf(Languages, "en");
    }

    internal static void Select(int index)
    {
        if ((uint)index >= Languages.Length) return;
        Index = index;
        try
        {
            Directory.CreateDirectory(DirectoryName);
            File.WriteAllText(FileName, Languages[index]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The current session still works on read-only profiles.
        }
    }

    internal static string Text(string key)
    {
        if (Index == 0) return key;
        if (Strings.TryGetValue(key, out var pair)) return Index == 1 ? pair.Japanese : pair.English;
        return ErrorText.Translate(key, Languages[Index]);
    }

    internal static string Format(string key, params object[] values) => string.Format(Text(key), values);

    // Only capture the markup literals once, before any file or user text
    // has been loaded. Never inspect text boxes, bindings or user filenames.
    internal static Action Capture(Window window)
    {
        var labels = new List<(DependencyObject Target, DependencyProperty Property, string Key)>();
        void Add(DependencyObject target, DependencyProperty property)
        {
            if (target.ReadLocalValue(property) is string key && Strings.ContainsKey(key)
                && !BindingOperations.IsDataBound(target, property))
                labels.Add((target, property, key));
        }
        void Collect(DependencyObject node)
        {
            if (node is FrameworkElement element)
            {
                Add(element, FrameworkElement.ToolTipProperty);
                Add(element, AutomationProperties.NameProperty);
            }
            if (node is TextBlock)
                Add(node, TextBlock.TextProperty);
            if (node is ContentControl)
                Add(node, ContentControl.ContentProperty);
            foreach (var child in LogicalTreeHelper.GetChildren(node))
                if (child is DependencyObject visual) Collect(visual);
        }
        Add(window, Window.TitleProperty);
        Collect(window);
        return () =>
        {
            foreach (var (target, property, key) in labels) target.SetCurrentValue(property, Text(key));
            window.FontFamily = new System.Windows.Media.FontFamily(Index == 1
                ? "Segoe UI, Yu Gothic UI, Meiryo UI" : "Segoe UI, Microsoft YaHei UI");
        };
    }

    static readonly Dictionary<string, (string English, string Japanese)> Strings = new()
    {
        ["音跃  ·  音乐球工作室"] = ("MusicBall Studio", "MusicBall スタジオ"),
        ["切回平面动画，保留音乐和剪辑"] = ("Switch to 2D while keeping your music and edits", "曲と編集内容を保ったまま2Dに切り替えます"),
        ["2D 平面"] = ("2D", "2D 平面"),
        ["立体琴键、滚珠和跟随镜头"] = ("A moving camera follows balls and 3D keys", "立体の鍵盤とボールをカメラが追います"),
        ["3D 立体"] = ("3D", "3D 立体"),
        ["音跃"] = ("MusicBall", "MusicBall"),
        ["音乐球工作室"] = ("Studio", "スタジオ"),
        ["上一拍  ←"] = ("Previous beat  ←", "前の拍  ←"),
        ["播放 / 暂停  空格键"] = ("Play / pause  Space", "再生／一時停止  スペース"),
        ["下一拍  →"] = ("Next beat  →", "次の拍  →"),
        ["拖入文件或点击导入   ·   Ctrl + O"] = ("Drop a file  ·  Ctrl + O", "ドロップ  ·  Ctrl + O"),
        ["音乐素材"] = ("Music", "音楽素材"),
        ["音视频识别"] = ("Audio / Video", "音声・動画"),
        ["拖入或点击选择音频、视频。自动转写可能漏音或多识别音符，原谱请直接拖入 MIDI。"] = ("Drop a recording or choose a file. Transcription can miss or add notes. For exact timing, import MIDI.", "音声か動画を選択、またはドロップします。採譜には誤差があるため、正確な演奏にはMIDIをご利用ください。"),
        ["拖入音频或视频转写"] = ("Transcribe audio", "音声から自動採譜"),
        ["MIDI 直读"] = ("Import MIDI", "MIDI 読み込み"),
        ["拖入或点击选择 MID、MIDI、RMI，按原谱读取音高、起音时间、力度与和弦。"] = ("Drop or select a MID, MIDI or RMI file to read pitch, timing, velocity and chords.", "MID、MIDI、RMIの音高・タイミング・強弱・和音を読み込みます。"),
        ["拖入原谱，逐音读取"] = ("Use score timing", "楽譜どおりに演奏"),
        ["内置示例"] = ("Demo", "デモ"),
        ["拖动定位，下方短线表示碰撞时刻"] = ("Drag to seek. Marks below show impact times.", "ドラッグで移動。下の目盛りは衝突のタイミングです。"),
        ["截取片段"] = ("Trim", "切り出し"),
        ["支持直接拖入音乐、视频或 MIDI"] = ("Drop audio, video or MIDI here", "音声、動画、MIDIをドロップ"),
        ["恢复整首"] = ("Full song", "全曲に戻す"),
        ["当前设为起点"] = ("Set start", "開始位置に設定"),
        ["当前设为终点"] = ("Set end", "終了位置に設定"),
        ["原声"] = ("Original", "原曲"),
        ["保留原声，按声音起点规划弹跳"] = ("Play the recording with bounces timed to its attacks.", "原曲を再生し、音の立ち上がりに合わせて弾ませます。"),
        ["主旋律"] = ("Melody", "主旋律"),
        ["自动转成单旋律 MIDI，选取显著音符"] = ("Transcribe only the main melody to MIDI.", "主旋律を単音のMIDIに変換します。"),
        ["多声部"] = ("Chords", "多声"),
        ["自动转为 MIDI，保留识别到的和弦音符"] = ("Transcribe multiple voices, including detected chords.", "検出した和音を含む複数の声部をMIDIに変換します。"),
        ["MIDI 原谱"] = ("MIDI score", "MIDI 楽譜"),
        ["按谱逐音触发"] = ("One hit per note", "音符ごとに発音"),
        ["选择 MIDI 演奏音色"] = ("Select the MIDI instrument", "MIDIの音色を選択します"),
        ["MIDI 音色"] = ("Instrument", "MIDI 音色"),
        ["八音盒"] = ("Music box", "オルゴール"),
        ["钢琴"] = ("Piano", "ピアノ"),
        ["木琴"] = ("Xylophone", "木琴"),
        ["钟琴"] = ("Bells", "鉄琴"),
        ["颤音琴"] = ("Vibraphone", "ビブラフォン"),
        ["尼龙吉他"] = ("Guitar", "ギター"),
        ["原曲配乐"] = ("Recording", "原曲音声"),
        ["保持 MIDI 的逐音碰撞，使用原曲作为配乐"] = ("Keep MIDI timing and play the original recording.", "MIDIのタイミングを保ち、原曲の音声を流します。"),
        ["撤销一次片段编辑   Ctrl + Z"] = ("Undo the last edit  Ctrl + Z", "直前の編集を取り消す  Ctrl + Z"),
        ["撤销"] = ("Undo", "元に戻す"),
        ["时间线剪辑"] = ("Timeline", "タイムライン"),
        ["分割、拖动排序、删除、拼接与插入乐句"] = ("Split, reorder, delete, join and insert clips", "分割、並べ替え、削除、結合、フレーズの挿入"),
        ["＋ 快弹片头"] = ("+ Intro", "＋ イントロ"),
        ["试敲一拍"] = ("Test hit", "試し打ち"),
        ["从游标附近的撞板前开始试听，调力度后可重复试敲"] = ("Play one nearby hit. Repeat after changing the force.", "カーソル付近の一打を試聴します。強さを変えて比較できます。"),
        ["保留碰撞时刻，重新规划路线"] = ("Change the route while preserving hit timing", "タイミングを保ち、ルートを変更します"),
        ["换条路线"] = ("New route", "ルート変更"),
        ["提前上色"] = ("Prelight", "事前点灯"),
        ["关闭时，主球和伴球的短板都要撞到才亮色"] = ("When off, pads light only on impact.", "オフにすると、ボールが当たるまでプレートは光りません。"),
        ["立体场景"] = ("3D scene", "3D シーン"),
        ["星夜彩虹"] = ("Starry Rainbow", "星空レインボー"),
        ["星芒"] = ("Star Trails", "星の軌跡"),
        ["冰川极光"] = ("Glacier Aurora", "氷河のオーロラ"),
        ["落日蜜桃"] = ("Peach Sunset", "桃色の夕暮れ"),
        ["星环共振"] = ("Orbital Echo", "星環の共鳴"),
        ["穿梭在圆形琴键间，撞击带出向外扩散的光波"] = ("Each hit on the circular keyboard sends out a wave of light.", "円形の鍵盤を打つたびに光の波が広がります。"),
        ["机械双奏"] = ("Mechanical Duet", "機械仕掛けの二重奏"),
        ["两颗霓虹球在蓝漆和木纹琴键上交替演奏"] = ("Two neon balls take turns on blue and wooden keys.", "2つのネオンボールが青と木目の鍵盤を交互に奏でます。"),
        ["水晶琴诗"] = ("Crystal Verse", "水晶の詩"),
        ["玻璃球、粉水晶琴键和可选的逐字歌词"] = ("Glass ball, pink crystal keys and optional lyrics", "ガラス玉とピンクの鍵盤。歌詞も表示できます。"),
        ["霓虹夜曲"] = ("Neon Nocturne", "ネオンの夜想曲"),
        ["粉色光带球沿暗墙弹跳，点亮彩色琴键"] = ("A pink-striped ball lights up keys on a dark wall.", "ピンクの光をまとうボールが暗い壁の鍵盤を照らします。"),
        ["钢琴雨"] = ("Piano Rain", "ピアノレイン"),
        ["16:9 横屏  ·  彩球按音高落向 88 键钢琴，推荐多声部或 MIDI"] = ("Landscape 16:9. Balls land by pitch on 88 keys. Best with MIDI or chords.", "16:9の横画面。音程に応じて88鍵にボールが落ちます。MIDIや多声モードがおすすめです。"),
        ["月下风铃"] = ("Moonlit Chimes", "月夜の風鈴"),
        ["音珠从下方飞起，敲响两排会摆动的风铃"] = ("Rising beads strike two rows of swinging chimes.", "下から飛び上がる玉が2列の風鈴を鳴らします。"),
        ["小球外观"] = ("Ball", "ボール"),
        ["场景原球"] = ("Scene default", "標準"),
        ["自定义小球"] = ("Set image", "画像を選ぶ"),
        ["选择图片或动图作为小球外观"] = ("Use a still or animated image for the ball", "静止画またはアニメーション画像をボールに使います"),
        ["2D 与 3D 分别保留上一次选择。把图片或视频拖到这里可设为背景。"] = ("2D and 3D remember separate settings. Drop an image or a video here.", "2Dと3Dの背景を別々に記憶します。画像や動画をここにドロップできます。"),
        ["背景墙"] = ("Backdrop", "背景"),
        ["随场景"] = ("Auto", "自動"),
        ["选择背景图片或静音视频"] = ("Choose a still or muted video background", "背景用の画像または無音動画を選択"),
        ["点击选择，或将图片或视频拖到背景墙。视频只取画面，音乐保持不变。"] = ("Drop or choose an image or video. The background video stays muted.", "クリックまたはドロップで背景を設定します。動画の音声は使いません。"),
        ["图片 / 视频"] = ("Import", "画像・動画"),
        ["移除"] = ("Remove", "削除"),
        ["恢复上一次使用的背景墙预设"] = ("Return to the last backdrop preset", "前の背景プリセットに戻す"),
        ["背景亮度"] = ("Brightness", "明るさ"),
        ["只调整背景，双击恢复 70%"] = ("Adjust the backdrop only. Double-click to reset to 70%.", "背景のみを調整します。ダブルクリックで70%に戻ります。"),
        ["裁切"] = ("Fill", "全面"),
        ["等比例铺满画面，裁去超出的部分"] = ("Crop to fill the frame", "縦横比を保ち、はみ出す部分を切り取ります"),
        ["完整"] = ("Fit", "全体"),
        ["完整显示素材，留空处补深色边"] = ("Show the full image with dark borders as needed", "余白を暗くして、画像の全体を表示します"),
        ["取景位置"] = ("Position", "表示位置"),
        ["素材较宽时从左到右，较高时从上到下。双击居中。"] = ("Pan horizontally or vertically. Double-click to center.", "横長なら左右、縦長なら上下に移動。ダブルクリックで中央に戻ります。"),
        ["视频起点"] = ("Start", "開始位置"),
        ["背景视频起点"] = ("Background video start", "背景動画の開始位置"),
        ["选段开始时从这里播放背景。用方向键逐帧调整，双击归零。"] = ("Start the background here. Use the arrow keys to step frames and double-click to reset.", "背景動画の開始位置を決めます。矢印キーでコマ送り、ダブルクリックで先頭に戻ります。"),
        ["循环"] = ("Loop", "ループ"),
        ["播完后回到设置的视频起点继续播放"] = ("Repeat from the selected start", "指定した開始位置から繰り返します"),
        ["停帧"] = ("Hold", "停止"),
        ["视频播完后保留最后一帧"] = ("Hold the final video frame", "最後のフレームを表示し続けます"),
        ["镜头远近"] = ("Zoom", "ズーム"),
        ["调节 3D 画面大小，双击恢复 100%"] = ("Adjust the 3D view. Double-click to reset to 100%.", "3D画面の大きさを調整します。ダブルクリックで100%に戻ります。"),
        ["粘贴逐字文字或导入 LRC / TXT 歌词"] = ("Paste words or import LRC / TXT lyrics", "文字を貼り付けるか、LRCまたはTXTを読み込みます"),
        ["＋ 琴键歌词"] = ("+ Lyrics", "＋ 歌詞"),
        ["钢琴视角"] = ("Camera", "カメラ"),
        ["自动运镜会随乐段调整角度。也可选择固定视角。"] = ("Auto tracks the music. You can also use a fixed view.", "曲に合わせて自動で動くカメラと、固定視点を選べます。"),
        ["自动运镜"] = ("Auto", "自動"),
        ["斜侧特写"] = ("Side", "斜め"),
        ["俯瞰全景"] = ("Overhead", "真上"),
        ["正面全景"] = ("Front", "正面"),
        ["球量"] = ("Balls", "球数"),
        ["原谱单球每个音符对应一颗球。连珠和瀑布会增加视觉伴球，不增加发声或计数。"] = ("Single shows one ball per note. Dense and Cascade add silent trails without extra hits.", "単球は音符ごとに1球です。連珠と滝は発音もカウントも増やさず、後続の球を追加します。"),
        ["原谱单球"] = ("Single", "単球"),
        ["密集连珠"] = ("Dense", "連珠"),
        ["瀑布球雨"] = ("Cascade", "滝"),
        ["结尾动作"] = ("Ending", "終わり方"),
        ["蹦床接住"] = ("Catch", "ネット"),
        ["落到弹力网上，回弹后停稳"] = ("Bounce on a trampoline and settle", "ネットで弾んでから止まります"),
        ["自由落下"] = ("Free fall", "自由落下"),
        ["从最后一键抛起，受重力加速落出画面"] = ("Fall out of view after the last key", "最後の鍵盤から跳び、画面外へ落下します"),
        ["预览结尾"] = ("Preview end", "最後を試聴"),
        ["从选段的最后几拍开始播放，导出会留够收尾时间"] = ("Play the last beats. Export includes the full ending.", "最後の数拍を再生します。書き出しには余韻も含まれます。"),
        ["弹跳密度"] = ("Density", "密度"),
        ["向左只保留重音，向右加入更多细节"] = ("Slide left for stronger accents only, right for more hits.", "左に動かすと強拍のみ、右に動かすと細かな音も拾います。"),
        ["撞击力度"] = ("Impact", "打つ強さ"),
        ["全曲力度。影响音量、音色亮度、短板回弹和粒子，双击恢复 100%"] = ("Adjust volume, tone, recoil and particles. Double-click for 100%.", "音量、音色、反動、粒子を調整します。ダブルクリックで100%に戻ります。"),
        ["移动速度"] = ("Ball speed", "球速"),
        ["只改变球速和路径长度，保持原曲速度"] = ("Change speed and path length without changing tempo", "テンポを変えずに球速と軌道の長さを調整します"),
        ["碰撞微调"] = ("Hit offset", "打点補正"),
        ["向左提前碰撞，向右延迟碰撞。双击归零"] = ("Left for earlier, right for later. Double-click to reset.", "左で早く、右で遅く。ダブルクリックでリセットします。"),
        ["预览校准"] = ("AV sync", "同期補正"),
        ["只影响试听。画面慢就向右调，声音慢就向左调。双击归零"] = ("Preview only. Slide right if video lags, left if audio lags. Double-click to reset.", "プレビュー専用。映像が遅ければ右、音が遅ければ左へ。ダブルクリックでリセットします。"),
        ["片头气泡"] = ("Intro title", "冒頭の文字"),
        ["片头显示约 4 秒"] = ("Show for about four seconds at the start", "冒頭の約4秒間に表示します"),
        ["听歌识曲"] = ("Guess the song", "曲名はなに？"),
        ["30 帧/秒"] = ("30 fps", "30 fps"),
        ["60 帧/秒"] = ("60 fps", "60 fps"),
        ["保存 MIDI"] = ("Save MIDI", "MIDI 保存"),
        ["保存所选区间为标准 MIDI 文件"] = ("Save the selection as standard MIDI", "選択範囲を標準MIDIファイルとして保存"),
        ["导出 MP4"] = ("Export MP4", "MP4 書き出し"),
        ["双排快弹"] = ("Fast intro", "高速イントロ"),
        ["本地导入"] = ("Import", "読み込み"),
        ["简谱乐句"] = ("Phrase", "フレーズ"),
        ["片段调整"] = ("Adjust", "区間調整"),
        ["拖到下方时间线，或点「添加到片头」"] = ("Drag to the timeline or choose Add intro", "タイムラインにドラッグするか、先頭に追加します"),
        ["拖到时间线插入"] = ("Drag to timeline", "ドラッグして挿入"),
        ["加 3 个引子音"] = ("3-note pickup", "導入音を3つ追加"),
        ["水平连击  ·  彩色双排短板"] = ("Double row of colorful pads", "カラフルな2列の連打"),
        ["乐句来源"] = ("Phrase source", "フレーズの種類"),
        ["1–7 为音阶，0 休止，/ 减半，- 延长。1' 升八度，5, 降八度，[135] 同时演奏。"] = ("1–7 scale, 0 rest, / half, - extend. Use 1' to go up an octave, 5, to go down and [135] for a chord.", "1～7は音階、0は休符、/ は半分、- は延長。1' は1オクターブ上、5, は1オクターブ下、[135] は和音です。"),
        ["导入文件"] = ("Add files", "ファイル追加"),
        ["拖入 MIDI、音频或视频"] = ("Drop MIDI, audio or video", "MIDI、音声、動画をドロップ"),
        ["已导入的素材"] = ("Imported files", "読み込み済みの素材"),
        ["源文件（秒）"] = ("Source (s)", "元ファイル（秒）"),
        ["从源文件的第几秒开始"] = ("Start time in the source file", "元のファイルの開始秒数"),
        ["至"] = ("to", "～"),
        ["结束秒数，空白表示到结尾"] = ("Leave blank to use the rest of the file", "空欄のままにすると末尾まで使用します"),
        ["结束留空将取到文件末尾。普通音乐自动转成主旋律。"] = ("Leave the end blank to use the rest. Audio is transcribed as a melody.", "終了位置を空欄にすると末尾まで使います。音声からは主旋律を抽出します。"),
        ["乐句速度"] = ("Tempo", "テンポ"),
        ["拼接方式"] = ("Placement", "挿入方法"),
        ["插入并顺延"] = ("Insert and shift later clips", "挿入して後続をずらす"),
        ["叠加演奏"] = ("Layer over existing clips", "重ねて演奏"),
        ["替换区间"] = ("Replace range", "区間を置換"),
        ["用游标"] = ("Cursor", "カーソル"),
        ["末尾"] = ("End", "末尾"),
        ["选中片段"] = ("Selection", "選択部分"),
        ["插入位置（秒）"] = ("Insert at (s)", "挿入位置（秒）"),
        ["结束秒数"] = ("End time in seconds", "終了秒数"),
        ["起始秒数"] = ("Start time in seconds", "開始秒数"),
        ["局部音色"] = ("Instrument", "区間音色"),
        ["保留各音原设置"] = ("Keep each note’s sound", "各音の設定を保持"),
        ["跟随全局音色"] = ("Use the global instrument", "全体の音色を使う"),
        ["局部力度"] = ("Velocity", "区間の強さ"),
        ["移调"] = ("Transpose", "移調"),
        ["添加到片头"] = ("Add intro", "先頭に追加"),
        ["插到游标"] = ("Insert at cursor", "カーソル位置に挿入"),
        ["取消"] = ("Cancel", "キャンセル"),
        ["完成剪辑"] = ("Apply edits", "編集を完了"),
        ["撤销 Ctrl + Z"] = ("Undo  Ctrl + Z", "元に戻す  Ctrl + Z"),
        ["重做 Ctrl + Y"] = ("Redo  Ctrl + Y", "やり直す  Ctrl + Y"),
        ["在游标处分割  Ctrl + B"] = ("Split at cursor  Ctrl + B", "カーソル位置で分割  Ctrl + B"),
        ["分割"] = ("Split", "分割"),
        ["拼接"] = ("Join", "結合"),
        ["去掉与右侧片段之间的分界线"] = ("Join this clip to the next", "右隣のクリップと結合"),
        ["复制"] = ("Copy", "複製"),
        ["紧接当前片段再复制一份  Ctrl + D"] = ("Duplicate after this clip  Ctrl + D", "直後に複製  Ctrl + D"),
        ["删除"] = ("Delete", "削除"),
        ["删除并合拢时间线  Delete"] = ("Delete and close the gap  Delete", "削除して間隔を詰める  Delete"),
        ["试听选段"] = ("Listen", "試聴"),
        ["缩小时间线"] = ("Zoom out", "縮小"),
        ["放大时间线"] = ("Zoom in", "拡大"),
        ["适应"] = ("Fit", "全体"),
        ["显示整首"] = ("Show full song", "全曲を表示"),
        ["点击标尺定位，拖动色块换序，拖白边修剪。"] = ("Click to seek, drag clips to reorder and drag edges to trim.", "目盛りで移動、ドラッグで並べ替え、白い端で長さを調整します。"),
        ["正在分析音乐"] = ("Analyzing audio", "音声を解析中"),
        ["打开文件夹"] = ("Open folder", "フォルダーを開く"),
        ["自定义小球  ·  音跃"] = ("Ball image  ·  MusicBall", "ボールの画像  ·  MusicBall"),
        ["恢复原球"] = ("Reset ball", "標準に戻す"),
        ["应用"] = ("Apply", "適用"),
        ["选择图片"] = ("Choose image", "画像を選択"),
        ["请选择一张图片"] = ("Select an image", "画像を選んでください"),
        ["琴键歌词  ·  音跃"] = ("Key lyrics  ·  MusicBall", "鍵盤の歌詞  ·  MusicBall"),
        ["导入 LRC / TXT"] = ("Import LRC / TXT", "LRC / TXT 読込"),
        ["琴键歌词"] = ("Key lyrics", "鍵盤の歌詞"),
        ["粘贴文字后，中文按字、英文按词从第一击排起。导入带时间的 LRC 可以指定每行的开始时间。"] = ("Paste lyrics to assign characters or words to successive hits. Import a timed LRC file to place each line precisely.", "歌詞を貼り付けると、最初の音から順番に文字や単語を割り当てます。LRCを読み込むと各行の開始位置を指定できます。"),
        ["输入歌词，或随琴键出现的短句…"] = ("Enter lyrics or a short message…", "歌詞や短いメッセージを入力…"),
        ["清空"] = ("Clear", "クリア"),
        ["应用歌词"] = ("Apply lyrics", "歌詞を適用"),
        ["编辑小球"] = ("Edit ball", "画像を編集"),
        ["点击标尺定位，拖动色块换序，拖白边修剪。滚轮缩放时间线。"] = ("Click to seek, drag to reorder and trim with the white edges. Scroll to zoom.", "目盛りで移動、ドラッグで並べ替え、白い端で長さを調整。ホイールで拡大・縮小します。"),
        ["自定义简谱"] = ("Custom numbered notation", "数字譜を入力"),
        ["复制选中片段"] = ("Copy selected clip", "選択中のクリップを複製"),
        ["正在应用剪辑"] = ("Applying edits", "編集を適用中"),
        ["生效区间（秒）"] = ("Range (s)", "適用区間（秒）"),
        ["应用到区间"] = ("Apply to range", "区間に適用"),
        ["叠加到时间线"] = ("Layer on timeline", "重ねて追加"),
        ["插入到时间线"] = ("Insert on timeline", "タイムラインに挿入"),
        ["先在下方选中片段，或填写精确时间。只改变区间内的起音。"] = ("Select a clip or enter times. Only notes starting in the range are affected.", "下のクリップを選ぶか、時間を入力します。区間内で始まる音だけを変更します。"),
        ["与原片段同时演奏，已有内容保持原位。"] = ("Play together with existing clips without moving them.", "既存のクリップは動かさず、一緒に演奏します。"),
        ["替换区间后，后面的音乐自动衔接。"] = ("Later clips move to follow the replacement.", "置換したあと、後続のクリップが自動でつながります。"),
        ["点击标尺定位，插入后其余音乐自动顺延。"] = ("Click the ruler to position the cursor. Later clips shift after insertion.", "目盛りで位置を指定します。挿入すると後続のクリップが移動します。"),
        ["添加素材"] = ("Add media", "素材を追加"),
        ["松开后插入到 "] = ("Drop to insert at ", "挿入位置 "),
        ["请选择要插入的文件。"] = ("Select a file to insert.", "挿入するファイルを選んでください。"),
        ["正在读取 MIDI 原谱"] = ("Reading MIDI", "MIDI を読込中"),
        ["正在提取乐句"] = ("Extracting phrase", "フレーズを抽出中"),
        ["文件中未识别到可用的音符。"] = ("No playable notes found.", "演奏できる音が見つかりません。"),
        ["速度可填写 40 到 300 之间的整数。"] = ("Enter a whole number from 40 to 300 BPM.", "40～300の整数でテンポを入力してください。"),
        ["自定义乐句"] = ("Custom phrase", "自作フレーズ"),
        ["正在读取素材"] = ("Loading media", "素材を読込中"),
        ["正在提取可演奏的音符"] = ("Extracting notes", "音符を抽出中"),
        ["已更新「"] = ("Updated “", "「"),
        ["」，点「试听选段」检查，完成剪辑后可导出。"] = ("”. Listen to the selection, then apply edits to export.", "」を更新しました。試聴してから編集を完了すると書き出せます。"),
        ["正在撤销"] = ("Undoing edit", "取り消し中"),
        ["这段时间内没有碰撞点，请重新选段。"] = ("No hits in this selection. Choose another range.", "区間内に打点がありません。範囲を選び直してください。"),
        ["音乐、MIDI 与视频|"] = ("Music, MIDI and video|", "音楽、MIDI、動画|"),
        ["|音频与视频|"] = ("|Audio and video|", "|音声と動画|"),
        ["|MIDI 原谱|"] = ("|MIDI score|", "|MIDI 楽譜|"),
        ["|所有文件|*.*"] = ("|All files|*.*", "|すべてのファイル|*.*"),
        ["主界面一次导入一个文件，多份素材请在时间线中添加。"] = ("Open one file here. Add multiple files on the timeline.", "ここでは1ファイルだけ開けます。複数の素材はタイムラインで追加してください。"),
        ["音视频"] = ("Media", "メディア"),
        ["MIDI · 原谱直读"] = ("MIDI · Score", "MIDI · 楽譜"),
        [" · 原声"] = (" · Original", " · 原曲"),
        [" · 音频转写"] = (" · Transcribed", " · 自動採譜"),
        ["选择 MIDI 原谱"] = ("Open MIDI score", "MIDI 楽譜を開く"),
        ["选择音频或带音轨的视频"] = ("Open audio or a video with sound", "音声または音声付き動画を開く"),
        ["选择 MIDI、音频或视频"] = ("Open MIDI, audio or video", "MIDI、音声、動画を開く"),
        ["更换素材"] = ("Replace", "変更"),
        ["请单独拖入一个文件"] = ("Drop one file", "1ファイルだけドロップ"),
        ["请拖入文件，不能拖入文件夹"] = ("Drop a file, not a folder", "ファイルをドロップ"),
        ["松开设背景"] = ("Drop here", "ここに追加"),
        ["松开设为背景图片"] = ("Set as backdrop", "背景画像に設定"),
        ["松开设为静音视频背景"] = ("Set as muted backdrop", "動画を背景に設定"),
        ["松开以直读 MIDI 原谱"] = ("Open MIDI score", "MIDI 楽譜を開く"),
        ["松开导入配乐 · 视频背景请拖到背景墙"] = ("Import as music", "音楽として読み込む"),
        ["松开以导入音视频"] = ("Import media", "音声・動画を読み込む"),
        ["无法读取文件，请确认文件仍可用。"] = ("Cannot read the file. Check whether it is still available.", "ファイルが読み込めません。保存場所を確認してください。"),
        ["暗夜剧场"] = ("Midnight", "夜の劇場"),
        ["晴空云海"] = ("Clouds", "青空と雲"),
        ["琥珀木纹"] = ("Wood", "木目"),
        ["极光星河"] = ("Aurora", "オーロラ"),
        ["象牙石纹"] = ("Marble", "大理石"),
        ["蓝灰板墙"] = ("Slate", "スレート"),
        ["编辑歌词"] = ("Edit lyrics", "歌詞を編集"),
        ["3D 引擎不可用。请保留 tools 文件夹并检查显卡驱动。\n"] = ("3D unavailable. Check the tools folder and graphics driver.\n", "3Dを利用できません。toolsフォルダーとグラフィックスドライバーを確認してください。\n"),
        ["平面动画"] = ("2D scene", "2D シーン"),
        ["横屏钢琴"] = ("Piano", "横向きピアノ"),
        ["推近可查看琴键细节。想看全键盘，可选正面全景并双击滑块复位。"] = ("Zoom in for detail. Select Front and double-click to reset for all 88 keys.", "拡大すると鍵盤がよく見えます。正面を選びダブルクリックでリセットすると全鍵を表示します。"),
        ["琴身标题"] = ("Piano title", "ピアノの題名"),
        ["标题显示在钢琴的计数器上方"] = ("Show the title above the counter", "カウンターの上にタイトルを表示します"),
        ["换个机位"] = ("New angle", "別の角度"),
        ["调整环绕镜头的初始角度"] = ("Change the starting camera angle", "カメラの開始角度を変更します"),
        ["提前亮键"] = ("Prelight", "事前点灯"),
        ["关闭时保留琴键材质，碰撞时才出现高光"] = ("When off, keys glow only on contact.", "オフにすると、ボールが当たったときだけ鍵盤が光ります。"),
        ["歌词时间和当前音乐没有对应的琴键，请确认时间标签。"] = ("No keys match the lyric times. Check the timestamps.", "歌詞の時刻に対応する鍵盤がありません。時刻タグを確認してください。"),
        ["图片和视频|"] = ("Images and videos|", "画像と動画|"),
        ["|图片|"] = ("|Images|", "|画像|"),
        ["|视频|"] = ("|Videos|", "|動画|"),
        ["正在读取背景"] = ("Loading backdrop", "背景を読込中"),
        ["静音视频"] = ("Video", "動画"),
        ["自选图片"] = ("Image", "画像"),
        ["静音 · "] = ("Muted · ", "無音 · "),
        ["居中"] = ("Center", "中央"),
        ["背景加载失败。"] = ("Cannot load backdrop. ", "背景を読み込めません。"),
        ["视频已导出"] = ("Video exported", "動画を書き出しました"),
        ["MIDI 已保存"] = ("MIDI saved", "MIDI を保存しました"),
        ["完成"] = ("Done", "完了"),
        ["正在读取音乐"] = ("Loading music", "楽曲を読込中"),
        ["准备内置示例…"] = ("Preparing demo…", "デモを準備中…"),
        ["正在准备 MIDI 演奏"] = ("Preparing MIDI", "MIDI 演奏を準備中"),
        ["原创八音盒演示曲"] = ("Original music box demo", "オリジナルのオルゴール曲"),
        ["未识别到音高，已保留原声"] = ("No pitch detected. Playing original audio.", "音程を検出できないため、原曲を再生します。"),
        ["MIDI 原谱读取失败。"] = ("Could not read MIDI. ", "MIDI を読み込めません。"),
        ["切换到主旋律或多声部即可选择音色"] = ("Choose Melody or Chords to select an instrument.", "主旋律または多声に切り替えると音色を選べます。"),
        ["正在播放原声。选主旋律或多声部，切换到撞板发声。"] = ("Original audio. Select Melody or Chords to play notes on impact.", "原曲を再生中です。主旋律または多声を選ぶと、衝突に合わせて発音します。"),
        ["当前播放原曲配乐。选择一种乐器即可撞板发声。"] = ("Playing the recording. Choose an instrument for live hits.", "原曲音声を再生中です。音色を選ぶと衝突に合わせて発音します。"),
        ["   ·   可撤销"] = ("   ·   Undo available", "   ·   取り消し可能"),
        ["进入时间线可分割、拖动拼接，或加入双排快弹片头。"] = ("Open the timeline to split, reorder and join clips or add an intro.", "タイムラインで分割、並べ替え、結合、イントロの追加ができます。"),
        ["音符越高，音高越高。拖动定位，方向键逐音预览"] = ("Higher marks indicate higher notes. Drag to seek or use the arrow keys to step.", "高い音ほど上に表示します。ドラッグで移動、矢印キーで1音ずつ試聴できます。"),
        ["正在切换音色"] = ("Switching instrument", "音色を切替中"),
        ["正在准备音色"] = ("Loading instrument", "音色を準備中"),
        ["正在切换模式"] = ("Switching mode", "モードを切替中"),
        ["保存所选区间的 MIDI 乐谱"] = ("Save selection as MIDI", "選択範囲をMIDIで保存"),
        ["标准 MIDI 文件|*.mid"] = ("Standard MIDI|*.mid", "標準MIDIファイル|*.mid"),
        [" - 音跃.mid"] = (" - MusicBall.mid", " - MusicBall.mid"),
        ["正在保存 MIDI"] = ("Saving MIDI", "MIDI を保存中"),
        ["无法启动音频设备，仍可拖动波形、导出视频。\n"] = ("Audio unavailable. You can still scrub and export.\n", "音声機器を起動できません。位置の変更と動画の書き出しは可能です。\n"),
        ["收起"] = ("Close", "閉じる"),
        ["起点需要早于终点，请先在波形上定位。"] = ("The start must precede the end. Set the cursor first.", "開始位置は終了位置より前にしてください。"),
        ["终点需要晚于起点，请先在波形上定位。"] = ("The end must follow the start. Set the cursor first.", "終了位置は開始位置より後にしてください。"),
        ["未检测到明显起音，可提高密度或换一首歌"] = ("No attacks found. Increase density or try another song.", "打点がありません。密度を上げるか曲を変更してください。"),
        ["切换到主旋律或多声部即可转为 MIDI"] = ("Select Melody or Chords to transcribe MIDI.", "主旋律または多声を選ぶとMIDIに変換できます。"),
        ["原声按节奏落球，选多声部可按音高演奏"] = ("Choose Chords to match balls to pitch.", "多声を選ぶと、音高に合わせて演奏します。"),
        ["保存音乐球视频"] = ("Save MusicBall video", "MusicBall 動画を保存"),
        ["MP4 视频|*.mp4"] = ("MP4 video|*.mp4", "MP4 動画|*.mp4"),
        [" - 音乐球.mp4"] = (" - MusicBall.mp4", " - MusicBall.mp4"),
        ["正在生成视频"] = ("Rendering video", "動画を書き出し中"),
        ["更换图片"] = ("Change image", "画像を変更"),
        ["选择小球图片"] = ("Choose ball image", "ボールの画像を選択"),
        ["小球图片|*.png;*.jpg;*.jpeg;*.webp;*.gif"] = ("Ball image|*.png;*.jpg;*.jpeg;*.webp;*.gif", "ボールの画像|*.png;*.jpg;*.jpeg;*.webp;*.gif"),
        ["导入琴键歌词"] = ("Import lyrics", "歌詞を読み込む"),
        ["歌词与文字|*.lrc;*.txt|全部文件|*.*"] = ("Lyrics and text|*.lrc;*.txt|All files|*.*", "歌詞とテキスト|*.lrc;*.txt|すべてのファイル|*.*"),
        ["歌词读取失败"] = ("Could not read lyrics", "歌詞を読み込めません"),
        ["留空即可隐藏琴键文字。"] = ("Leave blank to hide key labels.", "空欄にすると鍵盤の文字を非表示にします。"),
        ["星光琶音"] = ("Starlight arpeggio", "星明かりのアルペジオ"),
        ["流星上行"] = ("Rising meteor", "昇る流れ星"),
        ["轻快和弦"] = ("Upbeat chords", "軽快な和音"),
        ["晚安尾奏"] = ("Goodnight coda", "おやすみのコーダ"),
        ["星屑八音盒"] = ("Stardust Music Box", "星屑のオルゴール"),
        ["支持 PNG、JPG、GIF 和 WebP，动图会循环播放。图片会居中裁剪，请把主体放在画面中央。"] = ("PNG, JPG, GIF and WebP. Animations loop. Images are cropped from the center, so keep your subject in the middle.", "PNG、JPG、GIF、WebPに対応。アニメーションはループします。中央から切り抜くため、被写体を中央に配置してください。"),
        ["半音"] = ("st", "半音"),
        ["请输入 0 到 {0} 之间的秒数。"] = ("Enter a time between 0 and {0} seconds.", "0～{0}秒の範囲で入力してください。"),
        ["已拼接 {0} 个片段"] = ("{0} clips joined", "{0}個のクリップを結合しました"),
        ["片段 {0}/{1}    ·    {2:0.###} 秒"] = ("Clip {0}/{1}    ·    {2:0.###} s", "クリップ {0}/{1}    ·    {2:0.###} 秒"),
        ["{0} 击   ·   {1:0.###} 秒"] = ("{0} hits   ·   {1:0.###} s", "{0} 打   ·   {1:0.###} 秒"),
        ["移动片段 {0}"] = ("Move clip {0}", "クリップ {0} を移動"),
        ["{0} 次"] = ("{0} hits", "{0} 回"),
        ["选段  {0} – {1}  ·  {2} 次"] = ("{0} – {1}  ·  {2} hits", "選択  {0} – {1}  ·  {2} 回"),
        ["转写 {0} 个音符   ·   精确落键请拖入 MIDI 原谱"] = ("{0} notes detected   ·   Import MIDI for exact timing", "{0} 音を検出   ·   正確な演奏には MIDI を使用"),
        ["{0} 个音符   ·   {0} 次碰撞"] = ("{0} notes   ·   {0} hits", "{0} 音   ·   {0} 回の打点"),
        ["导出片段  ·  {0:0.0} 秒"] = ("Export clip  ·  {0:0.0} s", "区間を書き出す  ·  {0:0.0} 秒"),
        ["{0:N0} 个字符   ·   超出可用琴键的文字会省略。"] = ("{0:N0} characters. Text beyond the final key is omitted.", "{0:N0}文字。最後の鍵盤を超えた文字は省略します。"),
    };
}

public partial class Studio
{
    readonly Action applyUiLabels;
    bool defaultCaption = true, changingCaption;

    void InitializeLanguage()
    {
        UiLanguage.SelectedIndex = Localize.Index;
        UiLanguage.SelectionChanged += SelectLanguage;
        applyUiLabels();
        Caption.Text = Localize.Text("听歌识曲");
        Caption.TextChanged += (_, _) => defaultCaption = false;
    }

    void SelectLanguage(object sender, SelectionChangedEventArgs args)
    {
        if (UiLanguage.SelectedIndex < 0 || Cutting) return;
        Localize.Select(UiLanguage.SelectedIndex);
        applyUiLabels();
        if (defaultCaption && WithCaption.IsChecked != true)
        {
            changingCaption = true;
            try { Caption.Text = Localize.Text("听歌识曲"); }
            finally { changingCaption = false; defaultCaption = true; }
        }
        for (int i = 0; i < Papers.Children.Count; i++)
        {
            var item = (RadioButton)Papers.Children[i];
            item.ToolTip = Localize.Text(paperNames[i]);
            AutomationProperties.SetName(item, (string)item.ToolTip);
        }
        int phrase = PhraseSource.SelectedIndex;
        SetPhraseNames();
        PhraseSource.SelectedIndex = phrase;
        DisplayModes();
        SetWords(stageWords);
        SetBall(customBall);
        TrimLabel.Text = Localize.Text(TrimBar.Visibility == Visibility.Visible ? "收起" : "截取片段");
        if (song != null)
        {
            if (song.Source == null)
            {
                Song.Text = Localize.Text(song.Name);
                Song.ToolTip = Localize.Text("原创八音盒演示曲");
            }
            SyncMusic();
            UpdateRange();
        }
        Fit();
    }

    static string TrackName(Track track) => track.Source == null ? Localize.Text(track.Name) : track.Name;
    void SetPhraseNames() =>
        PhraseSource.ItemsSource = Phrases.Names.Concat(["自定义简谱", "复制选中片段"]).Select(Localize.Text).ToArray();
}
