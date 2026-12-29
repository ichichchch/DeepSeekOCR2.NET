# DeepSeek.OCR2.Core

DeepSeek-OCR-2 的 .NET 客户端包：托管本地推理进程，直接用 C# 对图片做 OCR。

本包只含托管代码与默认配置模板，**不含** Python 运行时、torch 依赖与模型权重；这些由本地服务在首次运行时自动补齐并缓存。

## 安装

```bash
dotnet add package DeepSeek.OCR2.Core
```

- **Windows**：无需预装 Python，首次运行自动准备便携运行时、pip 安装依赖、拉取模型快照。
- **Linux / macOS**：需自备 Python 3.10 以上版本（启动时校验版本）；便携运行时仅支持 Windows。
- 目标框架：`netstandard2.0`、`net8.0`、`net10.0`。

## 快速开始

识别单张图片：

```csharp
using DeepSeek.OCR2;

var result = await DeepSeekOcr2.RecognizeFileAsync(@"D:\test.jpg");
Console.WriteLine(result.Text);
```

复用会话（多次识别只启动一次模型，性能明显更好）：

```csharp
using DeepSeek.OCR2;

await using var session = await DeepSeekOcr2.CreateSessionAsync();

var request = DeepSeekOcr2Request.FromFile(@"D:\test.jpg") with
{
    Prompt = "<image>\nFree OCR."
};

var result = await session.Client.RecognizeAsync(request);
Console.WriteLine(result.Text);
```

## 主要类型

| 类型 | 作用 |
| --- | --- |
| `DeepSeekOcr2` | 便捷入口：`RecognizeFileAsync`、`CreateSessionAsync` |
| `DeepSeekOcr2Session` | 会话对象，持有服务、`HttpClient` 与客户端 |
| `DeepSeekOcr2Client` | 执行识别的客户端（`RecognizeAsync`） |
| `DeepSeekOcr2LocalServer` | 本地推理服务管理器（启动、停止、状态） |
| `DeepSeekOcr2Request` / `DeepSeekOcr2Response` | 请求与结果模型 |
| `DeepSeekOcr2LocalServerOptions` | 运行参数：设备、精度、超时、预热、离线资源目录 |

## 常用配置

```csharp
var options = new DeepSeekOcr2LocalServerOptions
{
    Device = "cuda",         // 默认 "cpu"；CUDA 需另行准备依赖
    DType = "float16",       // GPU 下可降低显存占用
    WarmupOnStart = true,    // 启动即预热模型
    OcrRequestTimeout = TimeSpan.FromMinutes(60),
};

await using var session = await DeepSeekOcr2.CreateSessionAsync(options);
```

默认配置模板随包复制到输出目录：`DeepSeek.OCR2/templates/deepseek-ocr2.defaults.json`。

## 支持的输入

- 图片文件：JPG、PNG、BMP、GIF、WebP、TIFF 等常见格式
- 图像字节：`DeepSeekOcr2Request.ImageBytes`
- PDF 需先逐页转成图片

## 配套的资产包

只装 Core 时，Python 运行时、离线 wheels、模型快照都在首次运行时获取。要求离线可用时，安装配套资产包（含资产的版本会把它们复制到输出目录 `DeepSeek.OCR2/bundled/`）：

| 包 | 作用 |
| --- | --- |
| `DeepSeek.OCR2.Assets.Python.win-x64` | 便携 Python 运行时 |
| `DeepSeek.OCR2.Assets.Wheels.win-x64` | 离线依赖 wheels |
| `DeepSeek.OCR2.Assets.Model` | 模型快照 |
| `DeepSeek.OCR2` | meta 包（= Core + 上述三个） |
| `DeepSeek.OCR2.Bundled` | 单包离线分发 |

## 更多

- 完整文档：<https://github.com/ichichchch/DeepSeekOCR2.NET/blob/main/dotnet/README.md>
- 模型权重：<https://huggingface.co/deepseek-ai/DeepSeek-OCR-2>

## 许可证

本项目基于 DeepSeek-OCR-2 模型构建；模型与论文版权归上游项目所有。
