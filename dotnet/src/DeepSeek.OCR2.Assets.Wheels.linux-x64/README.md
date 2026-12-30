# DeepSeek.OCR2.Assets.Wheels.linux-x64

DeepSeek.OCR2 在 Linux x64 上的**离线依赖 wheels**：torch 2.6.0+cpu、torchvision 0.21.0+cpu、torchaudio 2.6.0+cpu 与钉选的运行时依赖（transformers 4.46.3 等，manylinux cp312）。

## 作用

机器访问不了 PyPI / download.pytorch.org 时，运行时会从输出目录里的这套本地 wheels 安装依赖（`--no-index`），首次运行也不再需要任何包索引。

## 包里有什么

- **nuget.org 上的这个包**：只含构建集成（把内容复制到输出目录的 MSBuild 目标），不含 wheel 文件——准备好的 wheel 集超出图库单包体积上限。首次运行时改从 PyPI 安装。
- **私有源 / 本地离线打包的版本**：含 wheel 文件本身，构建时复制到输出目录 `DeepSeek.OCR2/bundled/wheels/linux-x64/`。

## 平台

仅 Linux x64（manylinux cp312 wheels，配 `DeepSeek.OCR2.Assets.Python.linux-x64` 的 CPython 3.12 使用）。Windows 请用 `DeepSeek.OCR2.Assets.Wheels.win-x64`。

## 配套

通常与 `DeepSeek.OCR2.Core`、`DeepSeek.OCR2.Assets.Python.linux-x64`、`DeepSeek.OCR2.Assets.Model` 一起使用；或直接装单包离线分发 `DeepSeek.OCR2.Bundled.linux-x64`。

## 更多

- 完整文档：<https://github.com/ichichchch/DeepSeekOCR2.NET/blob/main/dotnet/README.md>
