# DeepSeek.OCR2

DeepSeek-OCR-2 的 .NET meta 包：一次引用即拉入 `DeepSeek.OCR2.Core` 与三个 Windows 资产包（便携 Python 运行时、离线 wheels、模型快照），版本号自动对齐。

## 安装

```bash
dotnet add package DeepSeek.OCR2
```

## 这个包在不同源上意味着什么

| 还原来源 | 资产包内容 | 首次运行 |
| --- | --- | --- |
| nuget.org | 仅构建集成，不含资产文件 | 自动获取缺失的运行时、依赖与模型 |
| 私有源 / 本地离线打包 | 含完整资产文件 | 全部跳过在线引导 |

> 同名同版本在不同源上内容不同。内网机器请在 `NuGet.config` 里用 `<clear />` 只保留私有源，避免命中另一份内容。

## 三条安装路线

1. **在线机器**：直接装 `DeepSeek.OCR2`（或只装 `DeepSeek.OCR2.Core`），首次运行自动准备环境。
2. **内网机器（可访问私有源）**：私有源上放齐全部包，`NuGet.config` 只保留私有源，然后装本 meta 包；构建时资产被复制到输出目录 `DeepSeek.OCR2/bundled/`。
3. **物理隔离网络**：把 `DeepSeek.OCR2.Core.<版本>.nupkg` 与 `DeepSeek.OCR2.Bundled.<版本>.nupkg` 两个文件拷进内网，注册成本地源后安装 `DeepSeek.OCR2.Bundled`。

## 运行时行为

资产包复制到输出目录后，运行时自动优先使用离线资源：

- `DeepSeek.OCR2/bundled/python/.../python.exe` 存在 → 使用随包 Python，不再下载
- `DeepSeek.OCR2/bundled/wheels/win-x64/*.whl` 存在 → 以离线 wheel 源安装依赖（自动 `--no-index`）
- `DeepSeek.OCR2/bundled/models/DeepSeek-OCR-2` 存在且 `ModelName` 为默认值 → 加载本地模型目录

## 平台

核心客户端支持 `netstandard2.0`、`net8.0`、`net10.0`；资产包仅适用于 Windows x64。

## 更多

- 完整文档：<https://github.com/ichichchch/DeepSeekOCR2.NET/blob/main/dotnet/README.md>
- 核心客户端：<https://www.nuget.org/packages/DeepSeek.OCR2.Core>
