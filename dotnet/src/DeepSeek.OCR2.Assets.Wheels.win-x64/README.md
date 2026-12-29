# DeepSeek.OCR2.Assets.Wheels.win-x64

DeepSeek.OCR2 在 Windows x64 上的**离线依赖 wheels**：torch、torchvision、torchaudio 及其 Python 依赖，提前下载好，安装时不必连包索引。

## 作用

内网或隔离网络里最怕的就是 pip 找不到源。这个包把依赖提前备齐：运行时发现输出目录里有这份 wheels，就以它为本地源安装依赖并禁用索引，首次运行完全不需要访问 PyPI。

## 包里有什么

- **nuget.org 上的这个包**：只含构建集成（把内容复制到输出目录的 MSBuild 目标），不含 wheel 文件——准备好的 wheels 超出图库单包体积上限。首次运行时由本地服务从 PyPI 安装依赖。
- **私有源 / 本地离线打包的版本**：含 wheel 文件本身，构建时复制到输出目录 `DeepSeek.OCR2/bundled/wheels/win-x64/`，运行时自动以 `--no-index` 安装。

## 平台

仅 Windows x64（torch 轮子按平台分发）。

## 配套

通常与 `DeepSeek.OCR2.Core` 一起使用；也可以直接装 meta 包 `DeepSeek.OCR2`，一次拉齐三个资产包。

## 更多

- 完整文档：<https://github.com/ichichchch/DeepSeekOCR2.NET/blob/main/dotnet/README.md>
