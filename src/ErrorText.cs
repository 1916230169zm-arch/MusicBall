// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;

namespace MusicBall;

internal static class ErrorText
{
    // Use the same source messages as the CLI. Preserve diagnostics from codecs and Windows.
    static readonly Dictionary<string,(string En,string Ja)> Messages = new(StringComparer.Ordinal)
    {
        ["背景解码中断。"] = ("Background decoding stopped. ", "背景のデコードが中断されました。"),
        ["背景请选择本地图片或视频文件。"] = ("Choose a local image or video as your background.", "背景に使う画像または動画を選んでください。"),
        ["背景素材已被移动，请重新选择。"] = ("The background file has moved. Select it again.", "背景ファイルが移動されました。もう一度選んでください。"),
        ["背景中没有可读取的画面。"] = ("No frames could be read from this background.", "背景の映像を読み取れませんでした。"),
        ["编辑后超过 20 万个音符，请缩短片段。"] = ("Shorten the edit to 200,000 notes or fewer.", "編集後の音符が20万個を超えます。区間を短くしてください。"),
        ["编辑后的总时长不能超过 1 小时，请缩短片段。"] = ("Shorten the edit to one hour or less.", "編集後の長さを1時間以内にしてください。"),
        ["插入的片段太短，请扩大选段。"] = ("The clip is too short. Select a longer section.", "挿入するクリップが短すぎます。選択範囲を広げてください。"),
        ["插入的片段中有无效的音符，请重新选段。"] = ("Invalid notes in the clip. Select another section.", "挿入するクリップに無効な音符があります。選び直してください。"),
        ["当前乐谱与碰撞路线不匹配。"] = ("The score and ball path do not match.", "楽譜とボールの軌道が一致しません。"),
        ["短板与弹球未能全部接触，请重新规划路线。"] = ("Some keys were missed. Generate another path.", "ボールが一部の鍵盤に当たりません。軌道を変更してください。"),
        ["歌词文件超过 1 MB，请先分段。"] = ("Split the lyrics into files of 1 MB or less.", "歌詞ファイルを1 MB以下に分割してください。"),
        ["歌词文件为空，请选择有内容的文件。"] = ("The lyrics file is empty. Choose another file.", "歌詞ファイルが空です。別のファイルを選んでください。"),
        ["歌词中含有无效字符，请使用 TXT 或 LRC 文本文件。"] = ("Invalid characters in lyrics. Use a TXT or LRC file.", "歌詞に無効な文字があります。TXT または LRC を使ってください。"),
        ["歌词中重复的时间标签过多，请分段使用。"] = ("Too many repeated timestamps. Split the lyrics into smaller files.", "歌詞の時刻タグの重複が多すぎます。分割してください。"),
        ["歌词最多支持 20 万个字符，请分段使用。"] = ("Split the lyrics into sections of up to 200,000 characters.", "歌詞は20万文字以内に分割してください。"),
        ["简谱至少需要一个发声的音符，请输入 1 到 7。"] = ("Enter at least one note from 1 to 7.", "1〜7で音符を1つ以上入力してください。"),
        ["乐谱中有无效的音符，请重新导入。"] = ("Invalid notes in the score. Import it again.", "楽譜に無効な音符があります。もう一度読み込んでください。"),
        ["没有可用的音频数据，请换一个文件。"] = ("No audio found. Choose another file.", "音声が見つかりません。別のファイルを選んでください。"),
        ["片段的起止时间无效。"] = ("Invalid clip start or end time.", "クリップの開始または終了時刻が無効です。"),
        ["请把播放头移到片段内部再分割。"] = ("Move the playhead inside a clip before splitting.", "再生ヘッドをクリップの内側に移動してから分割してください。"),
        ["请保留工具目录中的 ffmpeg.exe。"] = ("Keep ffmpeg.exe in the tools folder.", "tools フォルダーに ffmpeg.exe を置いてください。"),
        ["请检查插入位置和乐句。"] = ("Check the position and phrase.", "挿入位置とフレーズを確認してください。"),
        ["请检查选段起止时间。"] = ("Check the start and end of the selection.", "選択範囲の開始と終了を確認してください。"),
        ["请将 MIDI 文件另存为标准格式 0 或 1 后再导入。"] = ("Save the MIDI as standard format 0 or 1 before importing.", "標準MIDI形式の0または1で保存してから読み込んでください。"),
        ["请另存为新文件，保留原始素材。"] = ("Choose a different filename to keep the original.", "元の素材を残すため、別名で保存してください。"),
        ["请切到 MIDI 演奏模式。"] = ("Switch to MIDI playback.", "MIDI 演奏に切り替えてください。"),
        ["请输入简谱，例如 1 3 5 [135]-。"] = ("Enter numbered notes, e.g. 1 3 5 [135]-.", "数字譜を入力してください。例 1 3 5 [135]-"),
        ["请输入有效的时间。"] = ("Enter a valid time.", "正しい時間を入力してください。"),
        ["请拖到片段之间或时间线两端。"] = ("Drag between clips or to either end of the timeline.", "クリップの間かタイムラインの端へドラッグしてください。"),
        ["请先切换到主旋律或多声部模式。"] = ("Select melody or polyphony first.", "先に主旋律か多声部を選んでください。"),
        ["请先选定要替换的一段。"] = ("Select a section to replace first.", "置き換える区間を選択してください。"),
        ["请先选择小球图片。"] = ("Choose a ball image first.", "ボールの画像を選んでください。"),
        ["请先选中一个片段。"] = ("Select a clip first.", "クリップを選択してください。"),
        ["请选择新的导出文件名，保留背景素材。"] = ("Use another filename to avoid overwriting the background.", "背景ファイルを上書きしないように、別名で書き出してください。"),
        ["请选择有效的 MIDI 导出区间，最长 1 小时。"] = ("Choose a valid MIDI range of up to one hour.", "MIDI の書き出し範囲は1時間以内で指定してください。"),
        ["请选择有效的导出区间。"] = ("Select a valid export range.", "有効な書き出し範囲を選んでください。"),
        ["请选择有音符的有效播放区间。"] = ("Select a playback range containing notes.", "音符のある再生範囲を選択してください。"),
        ["请至少保留一个发声的音符。"] = ("Keep at least one audible note.", "音の出る音符を1つ以上残してください。"),
        ["视频宽高应为正偶数，帧率应大于零。"] = ("Video dimensions must be positive even numbers and the frame rate must be positive.", "動画サイズには正の偶数、フレームレートには正の値を指定してください。"),
        ["试听设备已停止。"] = ("Audio device stopped. ", "再生デバイスが停止しました。"),
        ["输出文件不能与源文件同名同路径。"] = ("The output must differ from the source file.", "出力先には元ファイルと別の場所または名前を指定してください。"),
        ["未能读取背景视频时长，请先另存为 MP4。"] = ("Cannot read the video duration. Save the background as MP4 first.", "背景動画の長さが不明です。MP4 で保存し直してください。"),
        ["未识别出有明确音高的音符，请使用原声模式或更换音乐。"] = ("No pitched notes detected. Use the original audio or try another track.", "音高を検出できません。原音を使うか別の曲を選んでください。"),
        ["无法读取歌词文件，请检查访问权限和文件占用情况。"] = ("Cannot read the lyrics. Check file access and permissions.", "歌詞を読み込めません。アクセス権とファイルの使用状況を確認してください。"),
        ["无法读取小球，请选择有效的 PNG、JPG、GIF 或 WebP 图片。"] = ("Choose a valid PNG, JPG, GIF or WebP ball image.", "有効な PNG、JPG、GIF、WebP 画像を選んでください。"),
        ["无法检查背景文件。"] = ("Cannot check the background file.", "背景ファイルを確認できません。"),
        ["无法启动 Direct3D 11，请检查显卡驱动。"] = ("Cannot start Direct3D 11. Check your graphics driver.", "Direct3D 11 を起動できません。グラフィックスドライバーを確認してください。"),
        ["无法启动 FFmpeg。"] = ("Cannot start FFmpeg.", "FFmpeg を起動できません。"),
        ["无法启动背景视频解码器。"] = ("Cannot start the background video decoder.", "背景動画のデコーダーを起動できません。"),
        ["无法识别 MIDI 文件，请选择标准的 .mid、.midi 或 .rmi 文件。"] = ("Choose a standard .mid, .midi or .rmi file.", "標準の .mid、.midi、.rmi ファイルを選んでください。"),
        ["无法识别歌词编码，请另存为 UTF-8 文本后重试。"] = ("Save the lyrics as UTF-8 text and try again.", "歌詞を UTF-8 で保存し直してください。"),
        ["小球动图的帧信息不完整，请重新选择。"] = ("The animation has incomplete frames. Choose another file.", "アニメーションのフレーム情報が不完全です。別のファイルを選んでください。"),
        ["小球动图过大，请缩短至 240 帧以内或降低分辨率（总计不超过 2.4 亿像素）。"] = ("Reduce the animation to 240 frames and 240 million pixels in total.", "240フレーム以内、合計2億4000万画素以内にしてください。"),
        ["小球分辨率过大，请先缩小到 3200 万像素以内。"] = ("Reduce the image to 32 megapixels or less.", "画像を3200万画素以下に縮小してください。"),
        ["小球图片过大，请选择不超过 32 MB 的文件。"] = ("Choose an image of 32 MB or less.", "32 MB 以下の画像を選んでください。"),
        ["小球文件为空，请重新选择。"] = ("The image file is empty. Choose another image.", "画像ファイルが空です。別の画像を選んでください。"),
        ["修剪范围须在所选片段内，结束时间须晚于开始时间。"] = ("Trim inside the clip and make sure the end follows the start.", "クリップの中で、終了時刻が開始時刻より後になるように指定してください。"),
        ["需要成对的左右声道采样。"] = ("Stereo samples must be paired.", "左右チャンネルのサンプルを組にしてください。"),
        ["选段中没有可导出的 MIDI 音符。"] = ("There are no MIDI notes to export in this selection.", "選択範囲に書き出せる MIDI 音符がありません。"),
        ["选段中没有可用音符。"] = ("There are no usable notes in this selection.", "選択範囲に有効な音符がありません。"),
        ["一段简谱最多 4096 个字符，请分段插入。"] = ("Use up to 4,096 characters per phrase.", "数字譜は4096文字以内に分けてください。"),
        ["右侧没有可拼接的片段。"] = ("There is no clip to join on the right.", "右側に連結できるクリップがありません。"),
        ["找不到 MIDI 文件，请检查文件路径。"] = ("MIDI file not found. Check the path.", "MIDI ファイルが見つかりません。パスを確認してください。"),
        ["找不到 tools\\ffmpeg.exe，请保留程序附带的 tools 文件夹。"] = ("Missing tools\\ffmpeg.exe. Keep the tools folder beside the app.", "tools\\ffmpeg.exe が見つかりません。アプリと同じ場所に tools フォルダーを置いてください。"),
        ["找不到背景文件，请重新选择。"] = ("Background file not found. Choose it again.", "背景ファイルが見つかりません。選び直してください。"),
        ["找不到歌词文件，请检查文件路径。"] = ("Lyrics file not found. Check the path.", "歌詞ファイルが見つかりません。パスを確認してください。"),
        ["找不到可播放的音轨。"] = ("No playable audio track found.", "再生可能な音声トラックがありません。"),
        ["找不到音高识别模型。"] = ("Pitch detection model not found.", "音高認識モデルが見つかりません。"),
        ["这段时间内没有碰撞点，请扩大选段。"] = ("No impacts here. Select a longer section.", "この範囲には衝突がありません。選択範囲を広げてください。"),
        ["这份素材没有可解码的图像。请换用 JPG、PNG 或本地视频。"] = ("No frames could be decoded. Try a JPG, PNG or local video.", "映像をデコードできません。JPG、PNG またはローカル動画をお試しください。"),
        ["撞击发声不使用预录音轨。"] = ("Impact playback does not use a recorded track.", "衝突音の演奏では録音済み音声は使いません。"),
        ["MIDI 乐器编号应为 0 到 127。"] = ("Use a MIDI program number from 0 to 127.", "MIDI 楽器番号は0〜127で指定してください。"),
        ["MIDI 时长超过 1 小时，请先分段。"] = ("Split the MIDI into sections of up to one hour.", "MIDI を1時間以内に分割してください。"),
        ["MIDI 事件过多，请先分段。"] = ("Too many MIDI events. Split the file.", "MIDI イベントが多すぎます。分割してください。"),
        ["MIDI 文件超过 32 MB，请先分段。"] = ("Split the MIDI into files up to 32 MB.", "MIDI を32 MB 以下に分割してください。"),
        ["MIDI 文件中没有可播放的音符。"] = ("No playable notes in the MIDI file.", "MIDI ファイルに演奏できる音符がありません。"),
        ["MIDI 音符超过 20 万个，请先分段。"] = ("Split the MIDI into sections of up to 200,000 notes.", "MIDI を20万音以内に分割してください。"),
        ["速度应为 40 到 300 BPM。"] = ("Set the tempo from 40 to 300 BPM.", "テンポは40〜300 BPMで指定してください。"),
        ["快弹速度应为 96 到 160 BPM。"] = ("Set the intro tempo from 96 to 160 BPM.", "イントロは96〜160 BPMで指定してください。"),
        ["请选择列表中的乐句。"] = ("Choose a phrase from the list.", "リストからフレーズを選んでください。"),
        ["音频读取失败，请检查文件是否包含有效音轨。"] = ("Cannot read audio. Check for an audio track.", "音声トラックがあるか確認してください。"),
        ["视频编码失败，请检查保存位置和剩余空间。"] = ("Video encoding failed. Check the folder and available space.", "動画のエンコードに失敗しました。保存先と空き容量を確認してください。"),
        ["MIDI 文件不完整或事件格式错误，请检查原文件。"] = ("Incomplete or malformed MIDI events. Check the source file.", "MIDI が破損しているかイベント形式が正しくありません。"),
        ["同一音符不能混用升、降八度标记。"] = ("Do not mix octave up and down marks on one note.", "同じ音に上下両方のオクターブ記号は使えません。"),
        ["音高超出 MIDI 范围，请减少八度标记。"] = ("Pitch outside MIDI range. Remove some octave marks.", "MIDI の音域外です。オクターブ記号を減らしてください。"),
        ["和弦缺少右括号 ]。"] = ("The chord needs a closing ].", "和音の末尾に ] が必要です。"),
        ["和弦内请写 1 到 7 和八度标记，时值写在 ] 后面。"] = ("Use 1–7 and octave marks inside chords. Place lengths after ].", "和音内には1〜7とオクターブ記号を使い、音の長さは ] の後に付けてください。"),
        ["一个和弦最多包含 8 个音。"] = ("Use up to eight notes per chord.", "和音は8音までです。"),
        ["同一和弦内出现了重复音，请删除或调整八度。"] = ("Remove duplicate notes or adjust the octave.", "和音の重複音を削除するかオクターブを調整してください。"),
        ["和弦至少需要两个音，例如 [13] 或 [135]。"] = ("Use at least two notes, e.g. [13] or [135].", "和音には [13] や [135] のように2音以上必要です。"),
        ["时值标记要写在音符、休止符或和弦后，例如 1/ 0 [135]-。"] = ("Write lengths after notes, rests or chords, e.g. 1/ 0 [135]-.", "長さは音符、休符、和音の後に付けます。例 1/ 0 [135]-"),
        ["八度标记要紧跟 1 到 7，例如 1' 或 5,。"] = ("Place octave marks after 1–7, e.g. 1' or 5,.", "オクターブ記号は数字の直後に付けます。例 1' または 5,"),
        ["最多连续使用两个 /，即四分之一拍。"] = ("Use at most two slashes (one quarter beat).", "スラッシュは連続2個（4分の1拍）までです。"),
        ["一段简谱最长 512 拍，请分段插入。"] = ("Use at most 512 beats per phrase.", "数字譜は512拍以内に分割してください。"),
        ["一段简谱最多 2048 个音符，请分段插入。"] = ("Use at most 2,048 notes per phrase.", "数字譜は2048音以内に分割してください。"),
    };

    public static string Translate(string message, string lang)
    {
        if (lang is not ("en" or "ja") || string.IsNullOrEmpty(message)) return message;
        bool jp = lang == "ja";
        if (Messages.TryGetValue(message, out var exact)) return jp ? exact.Ja : exact.En;
        if (message.StartsWith("简谱第 ",StringComparison.Ordinal))
        {
            var m = Regex.Match(message, @"^简谱第 (\d+) 个字符附近，(.+)$");
            if (m.Success)
            {
                var n = m.Groups[1].Value;
                return (jp ? $"数字譜の{n}文字目付近　" : $"Near character {n}. ") +
                    Translate(m.Groups[2].Value, lang);
            }
        }
        if(message.StartsWith("无法识别“",StringComparison.Ordinal) && message.EndsWith("表示休止。",StringComparison.Ordinal))
            return jp ? "音符は1〜7、休符は0で入力してください。" : "Use 1–7 for notes and 0 for rests.";
        if(message.StartsWith("小球的第 ",StringComparison.Ordinal) && message.Contains("帧无法解码"))
            return jp ? "画像のフレームを読み取れません。" : "A frame of the ball image could not be decoded.";
        if(message.StartsWith("找不到小球图片“",StringComparison.Ordinal))
            return jp ? "ボールの画像が見つかりません。選び直してください。" : "Ball image not found. Choose another file.";
        if(message.StartsWith("无法绘制 3D 画面",StringComparison.Ordinal))
            return (jp ? "3D 描画に失敗しました " : "3D rendering failed ") + message["无法绘制 3D 画面".Length..];
        int end = message.IndexOf('。');
        if (end >= 0 && Messages.TryGetValue(message[..(end + 1)], out var prefix))
            return (jp ? prefix.Ja : prefix.En) + message[(end + 1)..];
        return message;
    }
}
