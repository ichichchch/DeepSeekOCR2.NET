# DeepSeek.OCR2.Core

DeepSeek-OCR-2 的 .NET 客户端包：托管本地推理进程，直接用 C# 对图片做 OCR。

本包只含托管代码与默认配置模板，**不含** Python 运行时、torch 依赖与模型权重；这些由本地服务在首次运行时自动补齐并缓存。

- 目标框架：`netstandard2.0`、`net8.0`、`net10.0`。
- **Windows**：无需预装 Python，首次运行自动准备便携运行时、pip 安装依赖、拉取模型快照。
- **Linux x64**：可预装 Python 3.10–3.13，或装 `DeepSeek.OCR2.Assets.Python.linux-x64`（python-build-standalone CPython 3.12.16 便携运行时）走完全离线路線。
- **其他平台**：需自备 Python 3.10–3.13（启动时校验版本范围；钉选的 torch 2.6.0 / tokenizers 0.20.3 依赖最高只发到 cp313，3.14+ 无法安装）；便携运行时自动下载仅支持 Windows。

## 三条使用路线

装好之后 C# API 完全一致，运行时自动识别资产来源，代码无需区分。三条路线按目标机器的网络情况选一条。

### 路线一：在线机器（默认）

直接装核心包，缺什么首次运行时自动补齐：

```bash
dotnet add package DeepSeek.OCR2.Core
```

首次运行会下载 Python 运行时、pip 安装 torch 依赖、拉取 DeepSeek-OCR-2 模型快照并缓存到本地，之后再运行不再需要网络。这一路线的首次启动最慢（模型快照数 GB）。

### 路线二：内网机器（可访问私有源）

私有源上放齐整条包线（Core + meta + 三个资产包），在解决方案根目录放一个只保留私有源的 `NuGet.config`：

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="private" value="https://你的私有源地址" />
  </packageSources>
</configuration>
```

然后装 meta 包（= Core + 全部三个资产包）：

```bash
dotnet add package DeepSeek.OCR2
```

构建时资产包会把 Python 运行时、wheels、模型快照复制到输出目录 `DeepSeek.OCR2/bundled/`，运行时检测到它们就跳过全部在线引导。私有源形式不限：文件共享、内网 BaGet / Azure Artifacts，或直接用放满 `.nupkg` 的文件夹路径。

> 同名同版本在不同源上内容不同：nuget.org 上的 `DeepSeek.OCR2` 与三个资产包是「集成形态」（只含构建集成、不含资产文件），私有源上同名同版本是含资产的完整包。内网机器务必用 `<clear />` 只保留私有源，避免 NuGet 缓存命中另一份内容。

### 路线三：物理隔离网络（拷两个文件进内网）

机器访问不到任何 NuGet 源时，用 U 盘等把下面两个包文件拷进去（Bundled 传递依赖 Core，这两个文件即可自给）：

- `DeepSeek.OCR2.Core.<版本>.nupkg`（约 130 KB）
- `DeepSeek.OCR2.Bundled.<版本>.nupkg`（约 5.2 GB，单包含全部资产）

在目标机上放进任意文件夹（例如 `D:\feed`），注册为本地源：

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="local" value="D:\feed" />
  </packageSources>
</configuration>
```

```bash
dotnet add package DeepSeek.OCR2.Bundled
```

引用 Bundled 等价于引用 meta 包：输出目录结构与运行时行为一致，只是全部资产来自同一个 nupkg，装完完全无需网络。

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

## 常用配置

```csharp
var options = new DeepSeekOcr2LocalServerOptions
{
    Device = "cuda",         // 默认 "cpu"；CUDA 需另行准备依赖
    DType = "float16",       // GPU 下可降低显存占用；CPU 默认 float32
    WarmupOnStart = true,    // 启动即预热模型
    OcrRequestTimeout = TimeSpan.FromMinutes(60),
};

await using var session = await DeepSeekOcr2.CreateSessionAsync(options);
```

CPU 部署提示：将 `DType` 设为 `"bfloat16"` 可把权重内存占用减半（识别结果可能略有差异）。加载权重时 Windows 报 os error 1455「页面文件太小」，表示可用内存（含页面文件）不足——请关闭大内存应用、扩大页面文件，或改用 `"bfloat16"`。环境变量 `DEEPSEEK_OCR2_CPU_THREADS` 可限制 CPU 推理线程数。

控制台进度：Python 子进程输出默认回显到控制台，格式为 Serilog 风格的 `[HH:mm:ss LVL]`——时间戳与级别标签带色（`OK` 绿加粗、`INF` 青、`DBG` 暗灰心跳、`WRN` 黄排队），内容本身不着色；内置进度消息以中文显示（首次回显时控制台自动切到 UTF-8），transformers 与 Python 警告级噪声及上游调试打印（`BASE:` / `=====` 等）已静音。输出被重定向时自动静默；`EchoServerOutputToConsole = false` 可关闭；`OutputDataReceived` 回调收到原始英文行，不受回显影响。

默认配置模板随包复制到输出目录：`DeepSeek.OCR2/templates/deepseek-ocr2.defaults.json`。

## 主要类型

| 类型 | 作用 |
| --- | --- |
| `DeepSeekOcr2` | 便捷入口：`RecognizeFileAsync`、`CreateSessionAsync` |
| `DeepSeekOcr2Session` | 会话对象，持有服务、`HttpClient` 与客户端 |
| `DeepSeekOcr2Client` | 执行识别的客户端（`RecognizeAsync`） |
| `DeepSeekOcr2LocalServer` | 本地推理服务管理器（启动、停止、状态） |
| `DeepSeekOcr2Request` / `DeepSeekOcr2Response` | 请求与结果模型 |
| `DeepSeekOcr2LocalServerOptions` | 运行参数：设备、精度、超时、预热、离线资源目录 |

## 支持的输入

- 图片文件：JPG、PNG、BMP、GIF、WebP、TIFF 等常见格式
- 图像字节：`DeepSeekOcr2Request.ImageBytes`
- PDF 需先逐页转成图片

## 配套的资产包

只装 Core 时，Python 运行时、离线 wheels、模型快照都在首次运行时获取。要求离线可用时，安装配套资产包（含资产的版本会把它们复制到输出目录 `DeepSeek.OCR2/bundled/`）：

| 包 | 作用 |
| --- | --- |
| `DeepSeek.OCR2.Assets.Python.win-x64` | Windows 便携 Python 运行时 |
| `DeepSeek.OCR2.Assets.Wheels.win-x64` | Windows 离线依赖 wheels |
| `DeepSeek.OCR2.Assets.Python.linux-x64` | Linux x64 便携 Python 运行时 |
| `DeepSeek.OCR2.Assets.Wheels.linux-x64` | Linux x64 离线依赖 wheels |
| `DeepSeek.OCR2.Assets.Model` | 模型快照（平台无关） |
| `DeepSeek.OCR2` | meta 包（= Core + win-x64 三个资产包，Windows 用） |
| `DeepSeek.OCR2.Bundled` | Windows 单包离线分发 |
| `DeepSeek.OCR2.Bundled.linux-x64` | Linux x64 单包离线分发 |

Linux x64 没有 meta 包：直接引用 Core + `Assets.Python.linux-x64` + `Assets.Wheels.linux-x64` + `Assets.Model`，或单包 `Bundled.linux-x64`。

## 更多

- 完整文档：<https://github.com/ichichchch/DeepSeekOCR2.NET/blob/main/dotnet/README.md>
- 模型权重：<https://huggingface.co/deepseek-ai/DeepSeek-OCR-2>

## 许可证

本项目基于 DeepSeek-OCR-2 模型构建；模型与论文版权归上游项目所有。
