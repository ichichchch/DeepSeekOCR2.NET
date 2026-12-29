# DeepSeek.OCR2.Assets.Model

DeepSeek-OCR-2 的**模型快照**：上游 `deepseek-ai/DeepSeek-OCR-2` 仓库里的权重与 tokenizer 文件，为离线使用而打包。

## 作用

模型体积是整个栈里最大的一块，首次从 Hugging Face 下载要等很久，隔离网络里更是根本下不动。这个包把快照提前备好：运行时发现输出目录里有它、且 `ModelName` 保持默认值，就直接加载本地目录，跳过下载。

## 包里有什么

- **nuget.org 上的这个包**：只含构建集成（把内容复制到输出目录的 MSBuild 目标），不含模型文件——准备好的快照超出图库单包体积上限。首次运行时由本地服务从 Hugging Face 下载快照。
- **私有源 / 本地离线打包的版本**：含模型文件本身，构建时复制到输出目录 `DeepSeek.OCR2/bundled/models/DeepSeek-OCR-2/`。

## 平台

与平台无关（权重是平台无关的），但三个资产包整体面向 Windows x64。

## 配套

通常与 `DeepSeek.OCR2.Core` 一起使用；也可以直接装 meta 包 `DeepSeek.OCR2`，一次拉齐三个资产包。

## 许可证

模型权重与许可证遵循上游仓库：<https://huggingface.co/deepseek-ai/DeepSeek-OCR-2>

## 更多

- 完整文档：<https://github.com/ichichchch/DeepSeekOCR2.NET/blob/main/dotnet/README.md>
