# DeepSeek.OCR2.Bundled

DeepSeek.OCR2 的**单包离线分发**：便携 Python 运行时、离线 torch wheels、DeepSeek-OCR-2 模型快照三样合为一个 nupkg。

## 作用

把 DeepSeek.OCR2 带进隔离网络最省事的办法：不用配私有源、不用拷四个包，拷这一个文件就行。

1. 把这个 nupkg 拷进内网任意目录（例如 `D:\feed`）；
2. 在 `NuGet.config` 里把它注册成本地源：

   ```xml
   <?xml version="1.0" encoding="utf-8"?>
   <configuration>
     <packageSources>
       <add key="local" value="D:\feed" />
     </packageSources>
   </configuration>
   ```

3. `dotnet add package DeepSeek.OCR2.Bundled`

安装后整套 OCR 不需要任何网络：没有 Python 下载、没有 PyPI 访问、没有模型拉取。

## 包里有什么

- **nuget.org 上的这个包**：只含构建集成（把内容复制到输出目录的 MSBuild 目标），不含资产文件——准备好的资产集超出图库单包体积上限。首次运行时由本地服务自行获取所需组件。
- **私有源 / 本地离线打包的版本**：含完整资产集，构建时复制到输出目录 `DeepSeek.OCR2/bundled/`，彻底离线运行。带资产的这一版才是为隔离网络准备的。

## 与 meta 包的关系

引用本包等价于引用 meta 包 `DeepSeek.OCR2`：输出目录结构一致、运行时行为一致，区别只是从一个包变成四个包。

## 体积

含资产的版本约 5.2 GB（模型快照占大头）。

## 平台

仅 Windows x64。

## 更多

- 完整文档：<https://github.com/ichichchch/DeepSeekOCR2.NET/blob/main/dotnet/README.md>
