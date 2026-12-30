# DeepSeek.OCR2.Bundled.linux-x64

DeepSeek.OCR2 在 Linux x64 上的**单包离线分发**：便携 Python 运行时、离线 torch wheels 与 DeepSeek-OCR-2 模型快照打在同一个包里。

## 作用

物理隔离（air-gapped）的 Linux 网络里装不了任何 NuGet 源 / PyPI / Hugging Face 时，把这一个 `.nupkg` 用 U 盘等带进去，目标机上注册为本地文件夹源，`dotnet add package DeepSeek.OCR2.Bundled.linux-x64` 即装即用，全程无网络。

引用它等价于引用 `DeepSeek.OCR2.Core` + `DeepSeek.OCR2.Assets.Python.linux-x64` + `DeepSeek.OCR2.Assets.Wheels.linux-x64` + `DeepSeek.OCR2.Assets.Model` 四件套：输出目录结构与运行时行为完全一致。

## 包里有什么

- **nuget.org 上的这个包**：只含构建集成，不含资产文件（完整资产超出图库单包体积上限）；缺失组件首次运行时自动获取。
- **私有源 / 本地离线打包的版本**：含全部资产，构建时复制到输出目录 `DeepSeek.OCR2/bundled/`（`python/linux-x64/`、`wheels/linux-x64/`、`models/DeepSeek-OCR-2/`）。

## 平台

仅 Linux x64。Windows 请用 `DeepSeek.OCR2.Bundled`。

## 提示

- 运行时会自动把包内解释器补上可执行位（NuGet 还原不保留 unix 权限位）。
- 内存不足的机器建议 `DType = "bfloat16"`，并把 `DEEPSEEK_OCR2_CPU_THREADS=1` 以避免多线程 BLAS 静默算错。

## 更多

- 完整文档：<https://github.com/ichichchch/DeepSeekOCR2.NET/blob/main/dotnet/README.md>
