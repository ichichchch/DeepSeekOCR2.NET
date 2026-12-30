# DeepSeek.OCR2.Assets.Python.linux-x64

DeepSeek.OCR2 在 Linux x64 上的**便携 Python 运行时**：python-build-standalone 的 CPython 3.12.16。本地推理服务就运行在它上面。

## 作用

装了它就不必在机器上安装系统 Python：运行时发现输出目录里带着这份运行时，就直接使用，不再要求 PATH 上有 Python，也不需要先用发行版包管理器装任何东西。运行时会自动把解释器补上可执行位（NuGet 还原不保留 unix 权限位）。

## 包里有什么

- **nuget.org 上的这个包**：只含构建集成（把内容复制到输出目录的 MSBuild 目标），不含运行时文件——准备好的运行时超出图库单包体积上限。首次运行时改用系统 Python（PATH 上任意 3.10–3.13）。
- **私有源 / 本地离线打包的版本**：含运行时文件本身，构建时复制到输出目录 `DeepSeek.OCR2/bundled/python/linux-x64/`。

## 平台

仅 Linux x64。Windows 请用 `DeepSeek.OCR2.Assets.Python.win-x64`；其他 Linux/macOS 架构请自行安装 Python 3.10–3.13（启动时会校验版本范围；钉选的 torch 2.6.0 依赖最高只发到 cp313，3.14+ 无法安装）。

## 配套

通常与 `DeepSeek.OCR2.Core`、`DeepSeek.OCR2.Assets.Wheels.linux-x64`、`DeepSeek.OCR2.Assets.Model` 一起使用；或直接装单包离线分发 `DeepSeek.OCR2.Bundled.linux-x64`。

## 更多

- 完整文档：<https://github.com/ichichchch/DeepSeekOCR2.NET/blob/main/dotnet/README.md>
