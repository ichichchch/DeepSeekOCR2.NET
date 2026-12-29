# DeepSeek.OCR2.Assets.Python.win-x64

DeepSeek.OCR2 在 Windows x64 上的**便携 Python 运行时**：可嵌入的 CPython 3.10.11。本地推理服务就运行在它上面。

## 作用

装了它就不必在机器上安装 Python：运行时发现输出目录里带着这份运行时，就直接使用，不再下载，也不需要管理员权限去装系统级 Python。

## 包里有什么

- **nuget.org 上的这个包**：只含构建集成（把内容复制到输出目录的 MSBuild 目标），不含运行时文件——准备好的运行时超出图库单包体积上限。首次运行时由本地服务自行引导一个 Python 运行时。
- **私有源 / 本地离线打包的版本**：含运行时文件本身，构建时复制到输出目录 `DeepSeek.OCR2/bundled/python/win-x64/`。

## 平台

仅 Windows x64。Linux / macOS 请自行安装 Python 3.10–3.13（启动时会校验版本范围；钉选的 torch 2.6.0 依赖最高只发到 cp313，3.14+ 无法安装）。

## 配套

通常与 `DeepSeek.OCR2.Core` 一起使用；也可以直接装 meta 包 `DeepSeek.OCR2`，一次拉齐三个资产包。

## 更多

- 完整文档：<https://github.com/ichichchch/DeepSeekOCR2.NET/blob/main/dotnet/README.md>
