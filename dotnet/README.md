# DeepSeek.OCR2 (.NET / NuGet)

DeepSeek.OCR2 是一个高性能 OCR 识别库，基于 **DeepSeek-OCR-2** 模型构建，提供简洁的 .NET API 接口。

- `DeepSeekOcr2` / `DeepSeekOcr2Session`：一键启动/复用服务的便捷入口
- `DeepSeekOcr2Client`：执行 OCR 识别的客户端
- `DeepSeekOcr2LocalServer`：本地服务管理器（自动处理依赖和模型加载）

## 安装

按目标机器的网络情况选择一条安装路线。三条路线装好后的 C# API 完全一致，运行时自动识别资产来源，代码无需区分；所有包版本号同步发布，各包保持同一版本即可。

### 路线一：在线机器（默认）

直接从 nuget.org 安装核心包，无需任何额外配置——缺 Python 时自动安装嵌入式运行时，缺依赖时 pip 安装，缺模型时自动下载快照：

```powershell
dotnet add package DeepSeek.OCR2.Core
```

也可以直接装 meta 包 `DeepSeek.OCR2`：在 nuget.org 上它是集成形态，装上后的实际效果与只装 Core 一致（区别只在于三个资产包会在首次运行时自动补齐）。

### 路线二：内网机器（可访问私有源）

私有源上需发布全部 9 个包（打包与推送方法见文末「仓库维护者」章节）。先在解决方案根目录放一个 `NuGet.config`，只保留私有源：

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="private" value="https://你的私有源地址" />
  </packageSources>
</configuration>
```

Windows 机器引用 meta 包（= Core + 三个 win-x64 资产包）：

```powershell
dotnet add package DeepSeek.OCR2
```

Linux x64 机器没有 meta 包，直接引用对应平台的资产组合（= Core + linux-x64 运行时与 wheels + 模型）：

```bash
dotnet add package DeepSeek.OCR2.Core
dotnet add package DeepSeek.OCR2.Assets.Python.linux-x64
dotnet add package DeepSeek.OCR2.Assets.Wheels.linux-x64
dotnet add package DeepSeek.OCR2.Assets.Model
```

构建时资产包会自动把 Python 运行时、wheels、模型快照复制到输出目录的 `DeepSeek.OCR2/bundled/` 下；运行时检测到 bundled 资产后会跳过全部在线引导（详见「离线/资产包的运行时行为」）。

私有源的形式不限：文件共享、内网 BaGet / Azure Artifacts，或直接把放满 `.nupkg` 的文件夹路径当作 source 使用。

### 路线三：物理隔离网络（拷两个文件进内网）

无法访问任何 NuGet 源的机器，用 U 盘等把下面两个包文件拷贝进去（Bundled 传递依赖 Core，这两个文件即可自给）：

- `DeepSeek.OCR2.Core.<版本>.nupkg`（约 130 KB）
- Windows 目标机：`DeepSeek.OCR2.Bundled.<版本>.nupkg`（约 5.2 GB，单包含全部 win-x64 资产）
- Linux x64 目标机：`DeepSeek.OCR2.Bundled.linux-x64.<版本>.nupkg`（约 6.5 GB，单包含全部 linux-x64 资产）

在目标机上放进任意文件夹（例如 `D:\feed`），在 `NuGet.config` 中注册为本地源：

```xml
<packageSources>
  <add key="local" value="D:\feed" />
</packageSources>
```

```powershell
dotnet add package DeepSeek.OCR2.Bundled
```

引用 `DeepSeek.OCR2.Bundled` 等价于引用 meta 包：同样的输出目录结构、同样的运行时行为，只是全部资产来自同一个 nupkg。

### 半离线拼装（可选）

资产包各自独立探测、独立生效，可以缺什么补什么，例如 Windows 机器已有 Python、只缺依赖与模型：

```powershell
dotnet add package DeepSeek.OCR2.Core
dotnet add package DeepSeek.OCR2.Assets.Wheels.win-x64
dotnet add package DeepSeek.OCR2.Assets.Model
```

Linux x64 机器同理：

```bash
dotnet add package DeepSeek.OCR2.Core
dotnet add package DeepSeek.OCR2.Assets.Wheels.linux-x64
dotnet add package DeepSeek.OCR2.Assets.Model
```

### 可用包说明

九个包 ID 在 nuget.org 与私有源上都有，**区别在于资产内容是否随包附带**：

| 包 | nuget.org | 私有源 / 本地 | 平台 | 说明 |
| --- | --- | --- | --- | --- |
| `DeepSeek.OCR2.Core` | 完整内容 | 完整内容 | 全平台 | 核心客户端 + 自动环境配置（默认在线安装依赖） |
| `DeepSeek.OCR2` | 集成形态 | 完整资产 | Windows | meta 包 = Core + win-x64 三个资产包 |
| `DeepSeek.OCR2.Assets.Python.win-x64` | 集成形态 | 完整资产 | Windows | Windows 便携 Python 环境（可选） |
| `DeepSeek.OCR2.Assets.Wheels.win-x64` | 集成形态 | 完整资产 | Windows | Windows 离线依赖包（可选） |
| `DeepSeek.OCR2.Assets.Python.linux-x64` | 集成形态 | 完整资产 | Linux x64 | Linux 便携 Python 运行时（python-build-standalone CPython 3.12.16，可选） |
| `DeepSeek.OCR2.Assets.Wheels.linux-x64` | 集成形态 | 完整资产 | Linux x64 | Linux 离线依赖包（manylinux cp312，可选） |
| `DeepSeek.OCR2.Assets.Model` | 集成形态 | 完整资产 | 全平台 | 模型快照（可选，平台无关） |
| `DeepSeek.OCR2.Bundled` | 集成形态 | 完整资产 | Windows | Windows 单包离线版本（全部 win-x64 资产，约 5.2 GB） |
| `DeepSeek.OCR2.Bundled.linux-x64` | 集成形态 | 完整资产 | Linux x64 | Linux 单包离线版本（全部 linux-x64 资产，约 5.6 GB） |

每个包在 nuget.org 上都有自己的描述（标题、说明、标签、发行说明）与包级 README，页面上不会共用同一段文字。

> **nuget.org 上的资产包是「集成形态」**：模型与 torch 依赖的体积远超 nuget.org 单包上限（约 250 MB），所以公开源的资产包只能退化成「集成占位」形态——只携带构建集成（copy-through targets），不含资产内容。缺少的组件在首次运行时自动获取（安装 Python 依赖、下载模型快照）。需要完整离线分发时，请在本地运行 `bundle\prepare-bundled-assets.ps1` 准备资产后重新打包，或推送到私有源。
>
> **描述会声明是否含资产**：每个包的描述末尾都有一行 `Asset content: included in this package.` / `Asset content: not included in this package.`，`verify-nupkg-content.ps1` 会拿它和包内实际文件比对——声明有却没有、声明没有却有，都会让打包失败。私有源上的同版本包因为真的带资产，描述会写成 included。
>
> **同名同版本、内容不同**：nuget.org 上的 `DeepSeek.OCR2` 与三个资产包自 1.0.5 起（含 1.1.0）都是集成形态，私有源上的同名同版本是含资产的完整包。内网机器请按路线二用 `<clear />` 只保留私有源，避免 NuGet 缓存命中另一份内容。

## 先决条件

- **Windows**：无需预装 Python，首次运行会自动配置所需环境
- **Linux x64**：可预装 Python 3.10–3.13（启动时校验版本范围；3.14+ 会因钉选的 torch 2.6.0 / tokenizers 0.20.3 没有 cp314 wheel 而被跳过），或安装 `DeepSeek.OCR2.Assets.Python.linux-x64` 资产包携带便携运行时；便携 Python 自动下载仅支持 Windows
- **其他 Linux / macOS**：需要预装 Python 3.10–3.13（启动时校验版本范围：低于 3.10 直接报错）
- **首次运行**：会自动下载模型和依赖项，请耐心等待

## 快速开始

### 基本使用

识别一张图片：

```csharp
using DeepSeek.OCR2;

var result = await DeepSeekOcr2.RecognizeFileAsync(@"D:\test.jpg");
Console.WriteLine(result.Text);
```

### 复用会话（性能更优）

多次调用时复用模型实例，速度更快：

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

### 基础配置示例

```csharp
using System;
using DeepSeek.OCR2;

var options = new DeepSeekOcr2LocalServerOptions
{
    // 设备选择："cpu" 或 "cuda"
    Device = "cpu",
    
    // 计算精度："float32" 或 "float16"
    DType = "float32",
    
    // 超时设置
    OcrRequestTimeout = TimeSpan.FromMinutes(30),
};

await using var session = await DeepSeekOcr2.CreateSessionAsync(options);
var result = await session.Client.RecognizeAsync(
    DeepSeekOcr2Request.FromFile(@"D:\test.jpg")
);
```

### 超时设置

- `OcrRequestTimeout`：单次 OCR 请求超时（默认 30 分钟）
- `BootstrapDownloadTimeout`：首次启动时下载组件的超时时间
- `StartupTimeout`：等待服务启动的超时时间

### 控制台进度显示

Python 子进程的输出默认回显到当前控制台，格式为 Serilog 风格的 `[HH:mm:ss LVL]`：时间戳与级别标签带色、内容本身不着色。内置进度消息以中文显示（首次回显时控制台自动切到 UTF-8 以防乱码），`OutputDataReceived` 回调与原始日志行仍为英文、便于工具解析。级别：`OK` 绿色加粗（里程碑，如 `模型加载完成，用时 25.3 秒`、`识别完成，用时 38.4 秒`）、`INF` 青色（阶段切换）、`DBG` 暗灰（识别心跳，每 5 秒，内容缩进）、`WRN` 黄色（排队等待）；pip / tqdm 输出原样透传、不加标签。为了保持回显干净，服务进程内静音 transformers 与 Python 的警告级输出（错误仍会显示，异常栈不受影响），模型快照里的上游调试打印（`BASE:` / `PATCHES:` / `=====`）也会在回显中隐藏——它们仍完整到达 `OutputDataReceived`。识别期间控制台例如：

```text
[14:23:51 INF] 服务器已启动，监听 127.0.0.1:51379
[14:23:52 INF] 正在加载模型 'deepseek-ai/DeepSeek-OCR-2' (device=cpu, dtype=float32)
[14:24:18 OK ] 模型加载完成，用时 25.3 秒
[14:24:18 INF] 开始识别
[14:24:23 DBG]   识别中（5 秒）
[14:24:28 DBG]   识别中（10 秒）
[14:24:56 OK ] 识别完成，用时 38.4 秒
```

颜色优先走 ANSI（自动开启 Windows 控制台的 VT 处理），不支持时退回 `Console.ForegroundColor` 分段着色。控制台输出被重定向（管道、CI 日志）时自动静默；需要完全关闭时：

```csharp
var options = new DeepSeekOcr2LocalServerOptions
{
    EchoServerOutputToConsole = false,   // 关闭控制台回显
};
```

自定义处理仍走 `OutputDataReceived` 回调逐行接收 stdout/stderr（回调收到的是带 `[deepseek-ocr2] ` 前缀的原始行，回显不影响回调）。

### 性能优化

**GPU 加速**（需要 CUDA 环境）：

```csharp
var options = new DeepSeekOcr2LocalServerOptions
{
    Device = "cuda",           // 使用 GPU
    DType = "float16",         // 降低显存占用
};
```

### 高级配置

**自定义模型和端口**：

```csharp
var options = new DeepSeekOcr2LocalServerOptions
{
    ModelName = "deepseek-ai/DeepSeek-OCR-2",  // 模型名称
    Host = "127.0.0.1",                         // 监听地址
    Port = 0,                                   // 0=自动找空闲端口
    WarmupOnStart = true,                       // StartAsync 返回前先预热加载模型
};
```

> **安全提示**：本地推理 HTTP 接口**没有任何身份验证**，请不要把 `Host` 设为 `0.0.0.0` 或非回环地址暴露到公网/局域网，除非你清楚自己在做什么并有防火墙保护。

### 结果保存与并发行为

- `SaveResults` 默认为 `false`：
  - 若未指定 `OutputDirectory`，识别完成后会自动删除服务端临时输出目录，响应中 `OutputDirectory` 为 `null`、`OutputFiles` 为空。
  - 若手动指定了 `OutputDirectory`，目录会保留，但 `SaveResults=false` 时 `OutputFiles` 仍为空（只保证 `Text` 返回最新识别结果）。
- 设置 `SaveResults = true` 时，才会在 `OutputDirectory` 中保留并返回 `result.mmd`、`result_ori.mmd`、`result_with_boxes.jpg` 等实际生成的文件列表，此时 `Text` 为写入 `result.mmd` 的识别文字。
- `Prompt` 需包含 `<image>` 标签（默认 `"<image>\nFree OCR."`）：底层模型只在该标签存在时才输出识别文字；自定义 `Prompt` 缺少标签时服务器会自动在开头补上 `"<image>\n"`。
- 本地服务通过内部锁串行执行模型推理（并发调用会排队执行，不会并发抢占显存），但 HTTP 服务本身并发接收请求，不会阻塞 `/health` 与 `/warmup`。

### 支持的输入格式

`FromFile`（或直接构造 `DeepSeekOcr2Request` 并设置 `ImageBytes`）只支持**图片**（JPG、PNG、BMP、GIF、WebP、TIFF 等）。服务端会把图片字节写成临时图像文件交给模型推理，**不支持直接传入 PDF 文件**；PDF 请先用 PDF 工具按页渲染为图片后再调用（多页可逐页并发请求，服务端会自动串行推理）。

**离线模式**：

```csharp
var options = new DeepSeekOcr2LocalServerOptions
{
    OfflineWheelDirectory = @"C:\wheels",       // 离线依赖目录
    PreferOfflineWheels = true,                 // 强制使用离线依赖
};
```

## 配置模板（contentFiles）

Core 包会把默认配置模板拷贝到引用方输出目录：

- `DeepSeek.OCR2/templates/deepseek-ocr2.defaults.json`

## 离线/资产包的运行时行为

只要你的输出目录下存在这些路径（由 meta 包、平台资产包组合或 `Bundled` 单包自动拷贝），运行时会自动优先使用离线资源，资产探测按**当前平台 RID**（如 `win-x64` / `linux-x64`）进行：

- `DeepSeek.OCR2/bundled/python/<rid>/<version>/...` 存在（Windows 找 `python.exe`，Linux 找 `bin/python3`）：优先使用随包 Python，不再要求系统 Python；Linux 下还会自动补上可执行位（NuGet 还原不保留 unix 权限位）
- `DeepSeek.OCR2/bundled/wheels/<rid>/*.whl` 存在：自动作为离线 wheel 源并默认启用 `--no-index`（完全离线安装，无需手动设置 `PreferOfflineWheels`；离线模式下 venv 引导也不访问 PyPI）
- `DeepSeek.OCR2/bundled/models/DeepSeek-OCR-2` 存在且包含模型文件：当 `ModelName` 为默认值时，自动改为加载该离线目录

目录结构（会被打入 `.nupkg` 并在引用方输出目录自动复制到 `DeepSeek.OCR2/bundled/`）：

- `dotnet/src/DeepSeek.OCR2/Bundled/python/<rid>/<version>/...`
- `dotnet/src/DeepSeek.OCR2/Bundled/wheels/<rid>/*.whl`
- `dotnet/src/DeepSeek.OCR2/Bundled/models/DeepSeek-OCR-2/...`

准备 bundled 资产（会下载大量内容；Windows 侧准备 win-x64，Linux 侧需 Docker 运行以在容器内解包与下载 wheels）：

```powershell
pwsh .\dotnet\bundle\prepare-bundled-assets.ps1 -TorchPreset cpu -ModelId deepseek-ai/DeepSeek-OCR-2        # win-x64
pwsh .\dotnet\bundle\prepare-bundled-assets.ps1 -Rid linux-x64 -TorchPreset cpu -SkipModel                     # linux-x64（模型快照两平台共用）
```

随后打包（九个包全量，`-SkipLinuxAssets` 可在只发 Windows 时跳过 Linux 侧）：

```powershell
pwsh .\dotnet\pack.ps1 -PackBundled
```

## 故障排查

### 首次运行很慢

首次启动需要下载模型和依赖项，可能需要较长时间。后续运行将直接使用本地缓存，速度会快很多。

如果担心超时，可以调大超时时间：

```csharp
var options = new DeepSeekOcr2LocalServerOptions
{
    OcrRequestTimeout = TimeSpan.FromMinutes(60),
};
```

### 内存不足错误

调试时如遇到内存相关错误提示：

- 关闭"启用诊断工具 (调试时)"
- 或先用 Ctrl+F5 跑通首次启动，再附加调试

### GPU 相关问题

如果设置 `Device="cuda"` 但报错，可能是因为：

- 当前环境没有安装 CUDA 版本的依赖
- 解决方法：改用 `Device="cpu"` 或使用完整包自动配置 CUDA 环境

## 工作原理

DeepSeek.OCR2 在本地启动一个优化的推理服务，.NET 客户端通过本地 HTTP 接口调用：

- **自动配置**：首次运行自动准备环境和依赖
- **智能缓存**：模型和依赖缓存在本地，后续离线使用
- **进程复用**：`session` 模式可复用模型实例，大幅提升性能
- **健康检查**：自动检测服务状态，确保可用性

HTTP 接口：

- `GET /health`：健康检查（响应含 `model_loaded` 表示模型是否已加载）
- `POST /warmup`：预加载模型（对应客户端 `WarmupOnStart = true`）
- `POST /ocr`：执行 OCR 识别

## 仓库维护者：本地打包 / 发布到 nuget.org

> **已发布的 1.0.0 无法原地修正**：nuget.org 的版本内容与描述在发布后不可修改（api.nuget.org 的 PATCH 会被 CDN 边缘拒绝），永久删除也不再开放。因此 nuget.org 上 1.0.0 的三个空壳资产包已被 unlist 并附上说明性弃用信息，`DeepSeek.OCR2.Bundled` 1.0.0 附了同样说明；`DeepSeek.OCR2.Core` 与 `DeepSeek.OCR2` 的描述本就准确，未作改动。后续版本请依赖下述打包防线生成与内容一致的描述。
>
> **1.0.2 起的发布策略**：nuget.org 承载整条包线（Core + meta + 三个资产包 + Bundled），保证每个包 ID 在图库上都可见；其中资产包与 Bundled 以「集成形态」发布（不含资产内容，因单包体积远超图库约 250 MB 的上限），描述如实标注。含资产的完整包走私有源 / 本地离线分发。旧版本（0.x 与 1.0.0）已被 unlist：unlist 不影响按精确版本安装，只是不再出现在搜索与图库索引里。
>
> **1.0.3 起的描述策略**：每个包各写各的描述——标题、说明、标签、发行说明、包级 README 都按这个包自己的角色写，不再共用同一段模板文字。因为已发布版本的元数据不可改，这套描述从 1.0.3 起生效。描述末尾必须带一行 `Asset content: included in this package.` 或 `Asset content: not included in this package.`，`verify-nupkg-content.ps1` 据此双向校验描述与包内实际文件是否一致。
> 1.0.4 起，核心包 `DeepSeek.OCR2.Core` 的描述直接给出安装与使用示例（一次性识别、会话复用、常用配置）以及三条使用路线，其包级 README 也按这三条路线展开。
> 1.0.5 起，Python 解释器自动探测只接受 3.10–3.13：钉选的 torch 2.6.0 / tokenizers 0.20.3 没有 cp314+ 的 wheel，3.14+ 会在 pip 安装阶段失败（`No matching distribution found for torch==2.6.0`）；Windows 上探测不到合用解释器时自动回退到下载的便携运行时，本地 venv 与解释器版本不匹配时会自动重建。
> 1.1.0 起，nuget.org 上整条包线只剩 1.1.0 为可见版本：所有历史版本（0.x 与 1.0.x）已 unlist（按精确版本仍可安装，relist 可回滚），私有源删除全部旧版套件、仅保留 1.1.0 的含资产完整包。本版内容与 1.0.8 相同，是版本对齐后的干净基线。
> 版本可见性维护：`.github/workflows/nuget-unlist.yml` 支持手动派发（输入要保留的版本号），把整条包线低于该版本的所有版本 unlist——用于跳号发布时收拢历史版本。

打包（输出到 `dotnet/artifacts/`；资产未准备时会拒绝打包空壳资产包）：

```powershell
pwsh .\dotnet\pack.ps1 -Configuration Release -Output artifacts
```

CI / 无资产环境下发布「集成占位」形态的资产包（描述会如实标明不含内容）：

```powershell
pwsh .\dotnet\pack.ps1 -Configuration Release -Output artifacts -PackPlaceholderAssets
```

发布到 nuget.org（默认只推送 `DeepSeek.OCR2.Core`；脚本会先校验每个包的描述与内容一致，再打包、推送）：

```powershell
$env:NUGET_API_KEY = "<your-nuget-api-key>"
pwsh .\dotnet\publish-nuget.ps1 -Version x.y.z
```

发布整条包线到 nuget.org（六个包 ID 全部推送，资产包强制以「集成形态」打包，描述如实标注不含内容）：

```powershell
$env:NUGET_API_KEY = "<your-nuget-api-key>"
pwsh .\dotnet\publish-nuget.ps1 -Version x.y.z -PublicGallery
```

如你在“系统环境变量/用户环境变量”里设置了 `NUGET_API_KEY`（或用 `setx`），需要重启当前终端/Visual Studio 才会生效。
如果 unlist 阶段返回 403，通常是 API Key 缺少 Unlist 权限，或当前账号不是这些包的 Owner。

推送到私有源并发布全部包（Core + meta + 资产包；没有本地资产时加 `-PackPlaceholderAssets`）：

```powershell
$env:NUGET_API_KEY = "<your-nuget-api-key>"
pwsh .\dotnet\publish-nuget.ps1 -Version x.y.z -Source <your-private-feed> -AllPackages -PackPlaceholderAssets
```

发布全部包时跳过超大 bundled 包：

```powershell
pwsh .\dotnet\publish-nuget.ps1 -Version x.y.z -Source <your-private-feed> -AllPackages -IncludeBundled:$false
```

只推送指定包（不做 unlist、不自动 pack，适合你自己控制流程）：

```powershell
$env:NUGET_API_KEY = "<your-nuget-api-key>"
pwsh .\dotnet\push.ps1 -PackageIds @("DeepSeek.OCR2.Core","DeepSeek.OCR2")
```

GitHub Actions 自动发布：

- 在仓库 Secrets 配置 `NUGET_API_KEY`
- 推送 tag `v*` 会触发发布工作流，工作流把整条包线（Core + meta + 三个资产包 + Bundled）推到 nuget.org；资产包在 CI 中没有本地资产，因此自动以「集成形态」打包
- 工作流也支持手动触发（workflow_dispatch），此时版本号取自 `dotnet/Directory.Build.props` 的 `DeepSeekOcr2Version`

```powershell
git tag v1.1.0
git push origin v1.1.0
```

## 许可证与归属

- 本项目基于 DeepSeek-OCR-2 模型构建
- 上游项目许可证：Apache License 2.0
- 本封装项目地址：https://github.com/ichichchch/DeepSeekOCR2.NET
