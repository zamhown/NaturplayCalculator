# Naturplay.Handwriting

把手写的数学式（笔画）读成 LaTeX 的 .NET 库，模型在本机处理器上运行，不联网。

- `InkStroke`、`InkPicture`：笔画，以及页面上已有的印刷符号（覆盖度位图）。
- `InkRaster`：把它们画成模型的输入（裁到墨迹、按比例放进 448×448、按训练时的方式归一化），纯托管代码，各平台结果一致。
- `LatexGrammar`：计算器能读的 LaTeX 的前缀规则。模型逐个记号输出时只接受仍然合法的记号，7 不会被读成 n，分数线旁的减号不会被读成等号。
- `InkEvidence`：笔画的形状与位置给出的证据。哪些记号页面上根本没有对应的笔迹（`Unwritten`），写了几个抬高的小符号也就是上标（`Raised`）。
- `HandwritingRecognizer`：加载模型、识别、支持取消。ONNX Runtime 1.32 的官方构建默认向微软上报使用遥测；这个类在运行库加载之前把 `ORT_DISABLE_TELEMETRY=1` 写进进程的原生环境，运行库因此不建事件库、不生成设备标识、不发任何请求。写不进去的平台上 `IsSupported()` 为假。调用方可用 `RecognitionRequest.Accept` 拒绝不可用的读法，用 `Also` 要求另外几种读法，用 `Forbidden` 与 `Superscripts` 传入笔画证据。
- 模型与来源见 [Model/MODEL.md](Model/MODEL.md)。应用、测试或工具在工程文件里引入 `build/Naturplay.Handwriting.Model.targets`，模型就会被拼接并复制到可执行文件旁的 `Handwriting` 目录。

评测见 `../Naturplay.Handwriting.Evaluation` 与 [docs/handwriting.md](../../docs/handwriting.md)。
