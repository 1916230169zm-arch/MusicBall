# 第三方组件和素材

音跃自有代码采用 GNU GPL 第 3 版（GPL-3.0-only），全文随仓库提供。下列第三方材料保留原有声明。构建时还原的包版本与内容哈希列于源码目录的 packages.lock.json。

| 组件 | 用途与来源 | 随附声明 |
| --- | --- | --- |
| Spotify Basic Pitch | [ICASSP 2022 模型](https://github.com/spotify/basic-pitch/tree/main/basic_pitch/saved_models/icassp_2022)，本地音频转写 | [Apache-2.0](tools/notices/Basic-Pitch.txt) · [来源](tools/notices/Model.txt) |
| Microsoft ONNX Runtime 1.23.2 | [模型推理](https://github.com/microsoft/onnxruntime) | [MIT](tools/notices/ONNXRuntime.txt) · [第三方组件](tools/notices/ONNXRuntime-ThirdParty.txt) |
| SkiaSharp 2.88.9 | [绘图与图像解码](https://github.com/mono/SkiaSharp) | [MIT](tools/notices/SkiaSharp.txt) · [Skia 组件](tools/notices/Skia-third-parties.txt) |
| NAudio 2.2.1 | [Core、WinMM 和 Wasapi](https://github.com/naudio/NAudio) | [MIT](tools/notices/NAudio.txt) |
| .NET 10 与 Windows Desktop | [托管运行时](https://github.com/dotnet/runtime) 与 [WPF](https://github.com/dotnet/wpf) | [运行时](tools/notices/NET-runtime.txt) · [桌面组件](tools/notices/Desktop-Runtime.txt) · [第三方组件](tools/notices/NET-third-parties.txt) |
| FFmpeg | [音视频解码及 MP4 编码](https://ffmpeg.org/)，由应用以独立进程调用 | [本地测试构建记录](tools/notices/FFmpeg.txt) · [GPLv3](tools/notices/GPLv3.txt) |

仓库内的 `src/nmp.onnx` 保持上游文件原样。SHA-256 为 `2c3c1d144bfa61ad236e92e169c13535c880469a12a047d4e73451f2c059a0ec`。

FFmpeg 二进制由构建者自行提供。构建脚本会把选定的程序复制到本地输出目录。随附的 FFmpeg 记录针对测试用的 9.0.2 essentials 构建。如要分发其他版本，请核对实际二进制的来源、构建选项、许可、对应源码和随附声明。本文与许可文件均不为第三方歌曲、录音和视频提供授权。

公开的 Windows 压缩包未捆绑 FFmpeg。图形界面首次发现缺少该文件时会征求同意，下载 [PyPI 上的 imageio-ffmpeg 0.8.2 Windows x64 包](https://pypi.org/project/imageio-ffmpeg/0.8.2/#files)，校验包和目标程序的 SHA-256，仅提取其中的 FFmpeg 9.0.2。也可以手动放入兼容版本，不进行联网设置。工具安装只访问 files.pythonhosted.org，不发送用户的音频、乐谱或视频。

工作室界面插画 `src/Art/Nocturne.png` 由 ImageGen 生成，提示词位于同目录。内置演示练习曲由 `src/Analysis.cs` 生成，预览截图和十个场景的演示视频均使用该曲。
