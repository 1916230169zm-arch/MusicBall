<p align="center"><a href="README.md">English</a>　·　<a href="README.zh-CN.md">简体中文</a>　·　<strong>日本語</strong></p>

[![音跃 · MusicBall](docs/banner.svg)](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#glass)

<p align="center"><strong><a href="https://1916230169zm-arch.github.io/MusicBall/?lang=ja#glass">▶ シーンを試聴</a>　　 <a href="https://github.com/1916230169zm-arch/MusicBall/releases/latest">Windows 版をダウンロード</a></strong></p>

メロディーに合わせて玉が跳ね、鍵盤や風鈴を鳴らす動画を作れます。MIDI の読み込みも、録音や動画からの採譜も、試聴から MP4 の書き出しまでパソコン上で完結します。

## ひとつの曲を、10通りのシーンで

サムネイルを選ぶと動画を再生できます。すべて内蔵曲「星屑のオルゴール」の同じフレーズを使った約12秒、60 fps の映像です。プレーヤーで音声をオンにしたり、シーンごとに MP4 を保存したりできます。

| [▶ 水晶の詩](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#glass) | [▶ ネオンの夜想曲](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#neon) | [▶ 機械仕掛けの二重奏](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#duet) | [▶ 月夜の風鈴](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#chimes) |
|:---:|:---:|:---:|:---:|
| [![水晶の詩](docs/media/glass.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#glass) | [![ネオンの夜想曲](docs/media/neon.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#neon) | [![機械仕掛けの二重奏](docs/media/duet.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#duet) | [![月夜の風鈴](docs/media/chimes.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#chimes) |
| [MP4](docs/media/glass.mp4) | [MP4](docs/media/neon.mp4) | [MP4](docs/media/duet.mp4) | [MP4](docs/media/chimes.mp4) |

[![Piano Rain](docs/media/piano.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#piano)

**[▶ ピアノレイン](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#piano)** · [MP4](docs/media/piano.mp4)　横長の画面に広がる88鍵のピアノ。音の高さに合わせて玉が降り注ぎます。カメラは正面・斜め・俯瞰・自動の4種類です。

| [▶ 星環の共鳴](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#orbit) | [▶ 星空レインボー](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#starry) | [▶ 氷河のオーロラ](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#glacier) | [▶ 桃色の夕暮れ](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#sunset) | [▶ 星の軌跡](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#starlight) |
|:---:|:---:|:---:|:---:|:---:|
| [![星環の共鳴](docs/media/orbit.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#orbit) | [![星空レインボー](docs/media/starry.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#starry) | [![氷河のオーロラ](docs/media/glacier.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#glacier) | [![桃色の夕暮れ](docs/media/sunset.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#sunset) | [![星の軌跡](docs/media/starlight.jpg)](https://1916230169zm-arch.github.io/MusicBall/?lang=ja#starlight) |
| [MP4](docs/media/orbit.mp4) | [MP4](docs/media/starry.mp4) | [MP4](docs/media/glacier.mp4) | [MP4](docs/media/sunset.mp4) | [MP4](docs/media/starlight.mp4) |

## 最初の動画を作る

1. Windows 版を展開し、`音跃音乐球.exe` を起動します。初回は英語で表示されます。右上の言語メニューで「日本語」を選び、スペースキーで内蔵曲を試聴できます。
2. 楽譜は「MIDI 読み込み」にドロップすると、音高、強弱、発音のタイミングを読み取れます。録音や動画は「音声・動画」にドロップします。歌声や残響、複数の楽器が重なると、採譜に誤差が出ることがあります。
3. シーンを選び、画像や動画を背景の欄にドロップします。曲はそのままで背景だけが変わります。ピアノレインと月夜の風鈴以外では、玉にも画像やアニメーションを使えます。
4. タイムラインで分割、連結、フレーズの挿入を行い、楽譜を MIDI として保存します。動画1本につき1シーンを使い、720p または1080p、30 または60 fps で書き出せます。ピアノは横長、ほかは縦長です。

> 初回起動時に FFmpeg が見つからない場合は、確認後に約37 MiB のパッケージをダウンロードできます。互換性のある ffmpeg.exe を tools フォルダーに置くこともできます。準備が終わるとオフラインで使えます。

> 録音や動画からの採譜には [Microsoft Visual C++ v14 ランタイム（x64）](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist?view=msvc-170#latest-supported-redistributable-version) も必要です。未導入の場合はマイクロソフトからインストールしてください。

![MusicBall Studio · 日本語](docs/studio-ja.jpg)

## ソースからビルドする

Windows x64、[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)、Visual Studio 2022 以降の C++ デスクトップ開発ツール、Windows SDK（`fxc.exe` を含む）が必要です。3D 描画には Direct3D 11 を使い、必要に応じて WARP に切り替わります。初回は NuGet またはローカルキャッシュが必要です。

ソースには FFmpeg の実行ファイルは含まれません。libx264、AAC、`scale` フィルターの `reset_sar` に対応する [FFmpeg](https://ffmpeg.org/download.html) を `tools/ffmpeg.exe` に置くか PATH に追加します。`-FFmpegPath` での指定も可能です。動作確認は FFmpeg 9.0.2 で行いました。リポジトリのルートで実行してください。

```powershell
.\build.ps1
.\test.ps1
```

実行ファイルを移動する際は `dist` 内の `tools` フォルダーも一緒にコピーしてください。テストでは内蔵曲を使って全10シーンと背景動画、玉の画像、フレーズ挿入を確認します。結果は `test-output` に保存されます。

### コマンドラインで書き出す

```powershell
& ".\dist\音跃音乐球.exe" --midi --demo "demo.mid" --mode full | Out-Host
& ".\dist\音跃音乐球.exe" --render "demo.mid" "crystal.mp4" --stage glass --voice piano --width 1080 --fps 60 | Out-Host
& ".\dist\音跃音乐球.exe" --render "demo.mid" "piano.mp4" --stage piano --camera front --rain cascade --width 1080 --fps 60 | Out-Host
```

[操作ガイドとコマンド一覧（中国語）](docs/guide.txt)

## ライセンス

本プロジェクトの独自コードは [GNU GPL 第3版](LICENSE)（`GPL-3.0-only`）で公開しています。モデルやライブラリのライセンスは[第三者の権利表記](THIRD_PARTY.md)をご覧ください。
