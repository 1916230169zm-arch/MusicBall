<p align="center"><a href="README.md">English</a>　·　<strong>简体中文</strong>　·　<a href="README.ja.md">日本語</a></p>

[![音跃 · MusicBall](docs/banner.svg)](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#glass)

<p align="center"><strong><a href="https://1916230169zm-arch.github.io/MusicBall/?lang=zh#glass">▶ 打开场景播放器</a>　　 <a href="https://github.com/1916230169zm-arch/MusicBall/releases/latest">下载 Windows 版</a></strong></p>

把一段旋律变成小球演奏的短片。拖入 MIDI，或从录音和视频里提取音符，选好场景就能在电脑上试听、剪辑并导出 MP4。

## 十种场景，同一首练习曲

点击封面播放。所有演示使用内置原创曲《星屑八音盒》的同一段旋律，每段约 12 秒，60 帧/秒。可在播放器里打开声音、切换场景或下载单条视频。

| [▶ 水晶琴诗](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#glass) | [▶ 霓虹夜曲](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#neon) | [▶ 机械双奏](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#duet) | [▶ 月下风铃](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#chimes) |
|:---:|:---:|:---:|:---:|
| [![水晶琴诗](docs/media/glass.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#glass) | [![霓虹夜曲](docs/media/neon.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#neon) | [![机械双奏](docs/media/duet.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#duet) | [![月下风铃](docs/media/chimes.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#chimes) |
| [MP4](docs/media/glass.mp4) | [MP4](docs/media/neon.mp4) | [MP4](docs/media/duet.mp4) | [MP4](docs/media/chimes.mp4) |

[![Piano Rain](docs/media/piano.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#piano)

**[▶ 钢琴雨](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#piano)** · [MP4](docs/media/piano.mp4)　横屏演奏，88 个琴键按音高接住彩球。可选正面、斜侧、俯瞰或自动运镜。

| [▶ 星环共振](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#orbit) | [▶ 星夜彩虹](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#starry) | [▶ 冰川极光](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#glacier) | [▶ 落日蜜桃](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#sunset) | [▶ 星芒](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#starlight) |
|:---:|:---:|:---:|:---:|:---:|
| [![星环共振](docs/media/orbit.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#orbit) | [![星夜彩虹](docs/media/starry.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#starry) | [![冰川极光](docs/media/glacier.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#glacier) | [![落日蜜桃](docs/media/sunset.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#sunset) | [![星芒](docs/media/starlight.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=zh#starlight) |
| [MP4](docs/media/orbit.mp4) | [MP4](docs/media/starry.mp4) | [MP4](docs/media/glacier.mp4) | [MP4](docs/media/sunset.mp4) | [MP4](docs/media/starlight.mp4) |

## 做出第一条视频

1. 解压 Windows 版，双击 `音跃音乐球.exe`。按空格试听内置曲，软件默认使用英文，右上角菜单可切换简体中文或日语，并记住你的选择。
2. 把乐谱拖入「MIDI 直读」，保留原谱的音高、力度和时间。录音或视频拖入「音视频识别」。人声、混响和多件乐器可能影响转写准确度。
3. 选一个场景。想用自己的背景时，将图片或视频拖到「背景墙」，它不会替换音乐。除钢琴雨和月下风铃外，其他场景都支持图片或动图球面。
4. 需要重排音乐时，在时间线中分割、拼接、插入乐句，完成后保存 MIDI。每条成片沿用一个场景，支持 720P 或 1080P、30 或 60 帧/秒。钢琴雨横屏，其余场景竖屏。

> Windows 版首次运行时，如果缺少 FFmpeg，可点「是」下载约 37 MiB 的工具包。也可手动把兼容的 ffmpeg.exe 放到 tools 文件夹。完成后可以离线使用。

> 音视频转写还需要 [Microsoft Visual C++ v14 运行库（x64）](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist?view=msvc-170#latest-supported-redistributable-version)。如果电脑缺少该组件，请从微软安装后再转写。

![MusicBall Studio · 简体中文](docs/studio-zh.jpg)

## 从源码构建

需要 Windows x64、[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)、Visual Studio 2022 或更新版本的 C++ 桌面开发工具和 Windows SDK（含 `fxc.exe`）。3D 使用 Direct3D 11，硬件不可用时尝试 WARP。首次还原依赖需要 NuGet 或本地缓存。

源码不含 FFmpeg 可执行文件。将支持 libx264、AAC 以及 `scale` 滤镜 `reset_sar` 参数的 [FFmpeg](https://ffmpeg.org/download.html) 放到 `tools/ffmpeg.exe` 或 PATH，也可以传入 `-FFmpegPath`。已测试 FFmpeg 9.0.2。在仓库根目录运行。

```powershell
.\build.ps1
.\test.ps1
```

`dist` 包含程序和 `tools` 运行目录，移动时请一起复制。测试脚本用内置乐谱验证十个场景以及视频背景、球面和乐句插入，样片保存在 `test-output`。

### 命令行示例

```powershell
& ".\dist\音跃音乐球.exe" --midi --demo "demo.mid" --mode full | Out-Host
& ".\dist\音跃音乐球.exe" --render "demo.mid" "crystal.mp4" --stage glass --voice piano --width 1080 --fps 60 | Out-Host
& ".\dist\音跃音乐球.exe" --render "demo.mid" "piano.mp4" --stage piano --camera front --rain cascade --width 1080 --fps 60 | Out-Host
```

[完整使用说明与参数表（中文）](docs/guide.txt)

## 开源许可

本项目自有代码采用 [GNU GPL 第 3 版](LICENSE)（`GPL-3.0-only`）。模型与依赖保留原有许可，见[第三方说明](THIRD_PARTY.md)。
