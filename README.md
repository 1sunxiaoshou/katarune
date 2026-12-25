<div align="center">
  <img src="resources/katarune-logo.png" alt="Katarune" width="144" />
  <h1>Katarune</h1>
  <p>
    <a href="https://github.com/1sunxiaoshou/katarune/releases/latest"><img src="https://img.shields.io/github/v/release/1sunxiaoshou/katarune" alt="最新版本" /></a>
    <a href="#下载与使用"><img src="https://img.shields.io/badge/Windows-x64-0078D4" alt="Windows x64" /></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/Apache_2.0-358055" alt="源码许可 Apache 2.0" /></a>
    <a href="https://www.electronjs.org/"><img src="https://img.shields.io/badge/Electron-2B2E3A?logo=electron" alt="Electron" /></a>
    <a href="https://unity.com/"><img src="https://img.shields.io/badge/Unity-222222?logo=unity" alt="Unity" /></a>
  </p>
  <strong>新一代的数字伙伴~</strong>
</div>

Katarune，创造与你共同生活的数字世界。

互发消息、一起游戏，在虚拟世界中玩耍；未来，拥有自己的躯体，能够观察、移动，探索现实世界。这是我们希望一步步实现的愿景。

## 目前的功能

- **对话**：用文字或语音和角色聊天，分享图片，也可以阅读网页、处理文件。
- **角色配置**：为每个角色设定性格和形象，选择音色、对话模型和语音服务。
- **长期记忆**：即使开启新对话，角色也能记得你的喜好和你们的共同经历。
- **桌面宠物**：角色可以出现在你的桌面上，用表情和动作回应你，陪你度过美好时光。
- **直播**：让你的角色在 B 站或抖音直播间亮相，与观众互动。

![主页面](docs/images/main.png)

![沉浸模式](docs/images/immersive.png)

![直播](docs/images/live.png)

## 下载与使用

目前为 Alpha 版本，支持 Windows x64。下载安装后，在设置中配置模型供应商和 API Key 即可使用。

[下载 Windows 安装包](https://github.com/1sunxiaoshou/katarune/releases/latest)

## 从源码开始

使用 Node.js **24.21.0** 与 npm **11.19.0**：

```powershell
git clone https://github.com/1sunxiaoshou/katarune.git
cd katarune
npm ci
npm run dev
```

源码运行的语音识别与桌面角色需要额外准备。离线语音模型使用 `npm run asr:download` 下载；默认角色包已包含 VRM 与动作资源，Unity Player 的构建方式见[开发指南](docs/开发指南.md)。仅运行 `npm run dev` 不会自动完成这些准备。

## 参与项目

欢迎通过 [Issues](https://github.com/1sunxiaoshou/katarune/issues) 分享使用反馈、报告问题或讨论新想法，也欢迎提交范围清晰的 Pull Request。

开发前可按需查阅[设计风格](docs/设计风格.md)、[系统架构](docs/系统架构.md)、[角色包规范](docs/角色包规范.md)与[开发指南](docs/开发指南.md)；使用编码 Agent 时，遵循 [AGENTS.md](AGENTS.md)。

## 致谢

感谢开源社区的分享与贡献，以下项目为 Katarune 的开发提供了技术支持与启发：

- [AI SDK](https://github.com/vercel/ai)
- [assistant-ui](https://github.com/assistant-ui/assistant-ui)
- [UniVRM](https://github.com/vrm-c/UniVRM)
- [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)
- [Codex](https://github.com/openai/codex)

## 许可证

本项目原创源码采用 [Apache License 2.0](LICENSE)，允许在遵守许可证的前提下使用、修改和商业分发。

## 免责声明

本项目使用了部分第三方代码及角色、模型、动画、音乐等资产，相关权利归各自权利人所有，使用与传播须遵循其授权条款。

如您认为本项目中的内容侵犯了您的合法权益，请通过 [Issues](https://github.com/1sunxiaoshou/katarune/issues) 联系我们，并提供相关权属说明及内容位置。我们将在核实后及时删除或作相应处理。
