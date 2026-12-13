# 模型来源与授权

| 文件 | 由来 | SHA-256 |
|---|---|---|
| `encoder.onnx`（`encoder.onnx.01`–`02` 顺序拼接） | `onnx/encoder_model_int8.onnx` | `f6757c000c4cda7f6286a999193446b6618735e97cf2b46b8e0d62e51cfc71a8` |
| `decoder.onnx`（`decoder.onnx.01`–`05` 顺序拼接） | `onnx/decoder_model_merged_int8.onnx` | `2590040b23aa50e76af8ad6c211edd34c1ed47439e31fd7b4ff935051b2efcac` |
| `tokenizer.json` | `tokenizer.json` | `ec4ca954798a092faf6fefcfa47fb5f85d76cdf6ab170b624ae1a683d53dae14` |

- 模型：TexTeller 3.0（OleehyO/TexTeller），ViT 编码器加 TrOCR 解码器，把公式图片读成 LaTeX。原仓库与权重标注 Apache-2.0。
- ONNX 文件：取自 Hugging Face 上的社区导出 `Ji-Ha/TexTeller3-ONNX-dynamic`（标注 Apache-2.0，`base_model` 为 OleehyO/TexTeller）的 int8 量化版，2026-12-09 经镜像站 hf-mirror.com 下载；不是原作者发布的文件。更换模型时应从官方权重自行导出，并更新上表与 `HandwritingModel.Sha256`。
- 训练数据：TexTeller 的数据集说明写明其手写部分“完全收集自现有开源工作，包含各测试集”，没有列出具体来源；这些来源各自的授权未能查证。
- 分片：单个文件不超过 48 MiB，仓库因此不需要大文件存储；`build/Naturplay.Handwriting.Model.targets` 在构建时按顺序拼接，测试 `TheModelBesideTheTestsIsThePublishedOne` 校验拼接结果的 SHA-256。
- 运行库：Microsoft.ML.OnnxRuntime 1.32.0（MIT），微软的开源项目，不属于 .NET 本身。它的官方构建带使用遥测并默认打开（见包内 `Privacy.md`），`HandwritingRecognizer` 在加载它之前用 `ORT_DISABLE_TELEMETRY=1` 关闭；升级运行库时须重新确认这个开关仍然有效。其原生库只有 win-x64、win-arm64、osx-arm64 与 Linux 版本，32 位 Windows 与 Intel Mac 上 `HandwritingRecognizer.IsSupported()` 为假。
