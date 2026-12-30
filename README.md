<!-- markdownlint-disable first-line-h1 -->

# DeepSeekOCR2.NET

DeepSeekOCR2.NET 是一个高性能 OCR 识别库，基于 **DeepSeek-OCR-2** 模型构建，提供简洁的 .NET API 接口。

- 模型来源（Hugging Face）：https://huggingface.co/deepseek-ai/DeepSeek-OCR-2
- 研究论文（PDF）：https://github.com/deepseek-ai/DeepSeek-OCR-2/blob/main/DeepSeek_OCR2_paper.pdf
- 详细使用文档：[dotnet/README.md](dotnet/README.md)

## 快速开始

### 1. 安装 NuGet 包

nuget.org 上的公开包是 `DeepSeek.OCR2.Core`（核心客户端；首次运行会自动下载 Python 依赖与模型快照）：

```bash
dotnet add package DeepSeek.OCR2.Core
```

nuget.org 上同时还有 meta 包与三个资产包（`DeepSeek.OCR2`、`DeepSeek.OCR2.Assets.*`、`DeepSeek.OCR2.Bundled`），它们以「集成形态」发布——只含构建集成、不含资产文件，缺失的组件在首次运行时自动获取。六个包各自有自己的描述与包级 README，包页上写明这个包做什么、含什么、不含什么。含资产的完整包走私有源或本地离线分发；离线与内网机器的安装路线（私有源 meta 包、隔离网络双文件）详见 [dotnet/README.md](dotnet/README.md)。

### 2. 基本使用

```csharp
using DeepSeek.OCR2;

// 识别图片
var result = await DeepSeekOcr2.RecognizeFileAsync(@"D:\test.jpg");
Console.WriteLine(result.Text);
```

### 3. 复用会话（性能更优）

```csharp
using DeepSeek.OCR2;

// 创建会话（可复用）
await using var session = await DeepSeekOcr2.CreateSessionAsync();

// 自定义提示词
var request = DeepSeekOcr2Request.FromFile(@"D:\test.jpg") with
{
    Prompt = "<image>\nFree OCR."
};

var result = await session.Client.RecognizeAsync(request);
Console.WriteLine(result.Text);
```

### 4. 支持的输入格式

- 图片文件：JPG、PNG、BMP、GIF、WebP、TIFF 等常见格式
- 图像字节：通过 `DeepSeekOcr2Request.ImageBytes` 直接传入图像字节
- 如需识别 PDF：请先将每页转换为图片再逐页调用（不直接支持传入 PDF 文件）

## 高级用法

### 批量识别

```csharp
var files = new[] { "page1.jpg", "page2.jpg", "page3.jpg" };
await using var session = await DeepSeekOcr2.CreateSessionAsync();

foreach (var file in files)
{
    var result = await session.Client.RecognizeAsync(DeepSeekOcr2Request.FromFile(file));
    Console.WriteLine($"{file}: {result.Text}");
}
```

### 自定义配置

```csharp
var options = new DeepSeekOcr2LocalServerOptions
{
    Device = "cuda",         // 使用 GPU（默认 "cpu"，CUDA 需安装对应依赖）
    DType = "float16",       // GPU 下可降低显存占用；CPU 默认 float32
    WarmupOnStart = true,    // 会话创建时先预热模型，后续首次识别不卡顿
};

await using var session = await DeepSeekOcr2.CreateSessionAsync(options);
```

CPU 部署提示：将 `DType` 设为 `"bfloat16"` 可把权重内存占用减半（识别结果可能略有差异）。加载权重时 Windows 报 os error 1455「页面文件太小」，表示可用内存（含页面文件）不足——请关闭大内存应用、扩大页面文件，或改用 `"bfloat16"`。环境变量 `DEEPSEEK_OCR2_CPU_THREADS` 可限制 CPU 推理线程数。

## 常见问题

### 首次运行很慢？

首次使用时会自动下载模型和依赖项，请耐心等待。后续运行将直接使用本地缓存。模型加载与识别会把进度回显到控制台，格式为 Serilog 风格的 `[HH:mm:ss LVL]`，内置进度消息以中文显示（级别标签分色：里程碑绿加粗 `OK`、阶段切换青 `INF`、心跳暗灰 `DBG`、排队黄 `WRN`，内容本身不着色）；transformers 与 Python 的警告级噪声、模型快照里的上游调试打印已在回显中静音，长等待不再刷英文输出；需要静默时设置 `EchoServerOutputToConsole = false`。

### 支持哪些平台？

- **Windows x64**：开箱即用——缺 Python 时自动下载便携运行时；离线资产包有 `DeepSeek.OCR2`（meta）、`DeepSeek.OCR2.Bundled` 等 win-x64 线。
- **Linux x64**：预装 Python 3.10–3.13，或安装 `DeepSeek.OCR2.Assets.Python.linux-x64` / `DeepSeek.OCR2.Bundled.linux-x64` 离线资产包（便携 CPython 3.12 + manylinux wheels + 模型，单包约 5.6 GB）。
- **其他平台**（其他架构 Linux / macOS）：支持在線路線，需自行安装 Python 3.10–3.13；暂无对应架构的离线资产包。

平台资产包对照与各平台安装路线详见 [dotnet/README.md](dotnet/README.md)。

### 如何离线使用？

首次运行后，所有依赖和模型都会缓存在本地，之后可以完全离线使用。

## 项目结构

```
DeepSeekOCR2.NET/
├─ dotnet/                    .NET 实现与示例
│  ├─ samples/                示例项目
│  └─ src/                    源代码
└─ README.md                  本文件
```

## 许可证与致谢

本项目基于 DeepSeek-OCR-2 模型构建。模型与论文版权归上游项目所有。
