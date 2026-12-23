<p align="center"><strong>English</strong>　·　<a href="README.zh-CN.md">简体中文</a>　·　<a href="README.ja.md">日本語</a></p>

[![音跃 · MusicBall](docs/banner.svg)](https://1916230169zm-arch.github.io/MusicBall/?lang=en#glass)

<p align="center"><strong><a href="https://1916230169zm-arch.github.io/MusicBall/?lang=en#glass">▶ Play the demos</a>　　 <a href="https://github.com/1916230169zm-arch/MusicBall/releases/latest">Download for Windows</a></strong></p>

Turn a melody into a short film. Drop a MIDI file, recording or video into MusicBall and watch glass marbles play the notes. Preview, edit and export locally on Windows.

## One melody, ten scenes

Select a cover to play a clip. Every scene plays the same passage from the built-in étude *Stardust Music Box*, about 12 seconds at 60 fps. Turn on sound in the player, switch scenes or download an individual MP4.

| [▶ Crystal Verse](https://1916230169zm-arch.github.io/MusicBall/?lang=en#glass) | [▶ Neon Nocturne](https://1916230169zm-arch.github.io/MusicBall/?lang=en#neon) | [▶ Mechanical Duet](https://1916230169zm-arch.github.io/MusicBall/?lang=en#duet) | [▶ Moonlit Chimes](https://1916230169zm-arch.github.io/MusicBall/?lang=en#chimes) |
|:---:|:---:|:---:|:---:|
| [![Crystal Verse](docs/media/glass.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=en#glass) | [![Neon Nocturne](docs/media/neon.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=en#neon) | [![Mechanical Duet](docs/media/duet.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=en#duet) | [![Moonlit Chimes](docs/media/chimes.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=en#chimes) |
| [MP4](docs/media/glass.mp4) | [MP4](docs/media/neon.mp4) | [MP4](docs/media/duet.mp4) | [MP4](docs/media/chimes.mp4) |

[![Piano Rain](docs/media/piano.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=en#piano)

**[▶ Piano Rain](https://1916230169zm-arch.github.io/MusicBall/?lang=en#piano)** · [MP4](docs/media/piano.mp4)　An 88-key piano in landscape. Each ball lands on the key for its pitch. Pick a fixed front, angled or overhead view, or let the camera follow the music.

| [▶ Orbital Echo](https://1916230169zm-arch.github.io/MusicBall/?lang=en#orbit) | [▶ Starry Rainbow](https://1916230169zm-arch.github.io/MusicBall/?lang=en#starry) | [▶ Glacier Aurora](https://1916230169zm-arch.github.io/MusicBall/?lang=en#glacier) | [▶ Peach Sunset](https://1916230169zm-arch.github.io/MusicBall/?lang=en#sunset) | [▶ Star Trails](https://1916230169zm-arch.github.io/MusicBall/?lang=en#starlight) |
|:---:|:---:|:---:|:---:|:---:|
| [![Orbital Echo](docs/media/orbit.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=en#orbit) | [![Starry Rainbow](docs/media/starry.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=en#starry) | [![Glacier Aurora](docs/media/glacier.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=en#glacier) | [![Peach Sunset](docs/media/sunset.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=en#sunset) | [![Star Trails](docs/media/starlight.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=en#starlight) |
| [MP4](docs/media/orbit.mp4) | [MP4](docs/media/starry.mp4) | [MP4](docs/media/glacier.mp4) | [MP4](docs/media/sunset.mp4) | [MP4](docs/media/starlight.mp4) |

## Make your first video

1. Extract the Windows archive and open `音跃音乐球.exe`. The studio opens in English by default and remembers your language choice. Press Space to hear the built-in song.
2. Drop a score on **Import MIDI** to preserve pitch, timing and velocity. Drop a recording or video on **Audio / Video** to transcribe it. Vocals, reverb and overlapping instruments can cause missed or extra notes.
3. Pick a scene. Drag a picture or video onto the background control to change the visuals without changing the music. All scenes except Piano Rain and Moonlit Chimes also accept a custom still or animated ball image.
4. Split and join clips or insert a phrase on the timeline. Save your score as MIDI, then export the selected scene at 720p or 1080p, 30 or 60 fps. Piano Rain is landscape. All other scenes are portrait.

> If FFmpeg is missing, the Windows app offers a verified 37 MiB download on first launch. You can also put a compatible ffmpeg.exe in the tools folder yourself. Once set up, MusicBall works offline.

> Audio and video transcription also requires the [Microsoft Visual C++ v14 runtime for x64](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist?view=msvc-170#latest-supported-redistributable-version). Install it from Microsoft if it is missing.

![MusicBall Studio · English](docs/studio-en.jpg)

## Build from source

Use Windows x64, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), Visual Studio 2022 or newer with Desktop development with C++, and the Windows SDK including `fxc.exe`. The 3D renderer uses Direct3D 11 with WARP fallback. The first restore needs NuGet access or a populated cache.

The source tree excludes the FFmpeg executable. Place a Windows build of [FFmpeg](https://ffmpeg.org/download.html) with libx264, AAC and `scale` support for `reset_sar` in `tools/ffmpeg.exe`, use PATH or pass `-FFmpegPath`. Tested with FFmpeg 9.0.2. Run these commands from the repository root.

```powershell
.\build.ps1
.\test.ps1
```

Keep the executable and `tools` together when moving the contents of `dist`. The smoke test renders all ten scenes plus a custom video background, ball image and phrase insertion. See `test-output` for the results.

### Command-line example

```powershell
& ".\dist\音跃音乐球.exe" --midi --demo "demo.mid" --mode full | Out-Host
& ".\dist\音跃音乐球.exe" --render "demo.mid" "crystal.mp4" --stage glass --voice piano --width 1080 --fps 60 | Out-Host
& ".\dist\音跃音乐球.exe" --render "demo.mid" "piano.mp4" --stage piano --camera front --rain cascade --width 1080 --fps 60 | Out-Host
```

[Full guide and command reference in Chinese](docs/guide.txt)

## License

Original code is available under the [GNU GPL version 3](LICENSE) (`GPL-3.0-only`). Models and dependencies retain their own licenses. See [third-party notices](THIRD_PARTY.md).
