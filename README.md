<div align="center">

# 大肥译 · DaFeiYi 🐳

**专为论文精读与双语协作打造的 Windows 原生 .NET 8 悬浮翻译、润色与桌面肥鱼插件**

[![Release](https://img.shields.io/badge/Version-v3.1.0-157FA4?style=flat-square)](https://github.com/gary1110086/deepseek-dafeiyi-translator/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=flat-square)](#开始使用)
[![Runtime](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4?style=flat-square)](#从源码构建与测试)
[![License](https://img.shields.io/badge/License-MIT-1C8A68?style=flat-square)](LICENSE)

**简体中文** · [English](README.en.md) · [日本語](README.ja.md)

[**下载 Windows 版**](https://github.com/gary1110086/deepseek-dafeiyi-translator/releases/latest) · [**一分钟上手**](docs/getting-started.md) · [**仓库架构**](docs/repository-layout.md) · [**问题反馈**](https://github.com/gary1110086/deepseek-dafeiyi-translator/issues/new/choose)

</div>

---

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/images/v3-reading-ocean.png" alt="海盐肥鱼主题 · PDF 断行自愈 · 思考流折叠 · 单击公式复制 LaTeX" />
      <br /><sub><b>海盐肥鱼 · 学术精读</b>（PDF 断行自愈 · 折叠思考流 · 单击复制 LaTeX）</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/images/v3-polish-diff.png" alt="润色逐词 Diff 对照与一键回写替换" />
      <br /><sub><b>写译闭环 · 逐词 Diff & 一键替换</b>（红删青增对照 · <code>Ctrl+Enter</code> 无痕替回原软件）</sub>
    </td>
  </tr>
</table>

## ✨ v3.1 核心亮点

### 0. 「解」模式联网查证 & 多 Agent 调度（v3.1 新特性）
- **第一性原理极简切换**：浮窗顶栏胶囊与划词小胶囊右键「解」一键切 **直解**（秒回不联网）/ **联网**（实时网页 + arXiv / OpenAlex 学术论文查证 + 网页精读）/ **查论文 · 推公式 · 排报错** 与自定义 Agent；直解完成后底栏一键 **「联网查」** 立即升级查证，检索中底栏一键 **「停止」** 随时中断。
- **免配置检索 + 官网原生联网解锁**：API 模式下支持 DeepSeek Function Calling 多步检索（不支持 `tools` 的接口自动降级为 RAG 注入），开箱即用免 Key 网页与学术检索，也支持在设置「联网与 Agent」中选配 Tavily / Brave / SearXNG（密钥经 DPAPI 加密）；DeepSeek 官网账号模式下自动联动网页原生的「联网搜索」。
- **内置助手 + 外部 CLI / HTTP Agent 调度**：内置 **查论文 / 推公式 / 排报错** 三大专题助手；支持一键探测本机 `PATH` 中的 `codex / claude / gemini / agy` CLI（采用安全 `ArgumentList` + UTF-8 `stdin` 投递，杜绝 Shell/批处理注入）或接入 Ollama / OpenAI 兼容外部 HTTP Agent。
- **高可读性学术排版**：顶部可折叠「执行轨迹与思考抽屉」实时展示每一步检索/调度并在正文输出时自动收起；首段结构化「核心结论」引文块配合 `[1][2]` 编号标注，底部展示**可点击来源芯片条**（单击浏览器打开，右键复制链接或 Markdown 引用，并随历史记录完整留存）。

<table>
  <tr>
    <td width="47%" align="center">
      <img src="docs/images/v3.1-explain-ocean.png" alt="v3.1 联网查证 · 执行轨迹抽屉 · 核心结论卡片 · 可点击来源芯片" />
      <br /><sub><b>v3.1 联网 & 来源芯片</b>（执行轨迹折叠 · <code>[1][2]</code> 引用 · 单击直达论文与网页）</sub>
    </td>
    <td width="53%" align="center">
      <img src="docs/images/v3.1-settings-agent-ocean.png" alt="设置中心「联网与 Agent」页" />
      <br /><sub><b>联网与 Agent 调度中心</b>（免配置网页/学术检索 · 一键探测本机 CLI Agent）</sub>
    </td>
  </tr>
</table>

### 1. 写译闭环：润色逐词对照 + 一键回写替换
- **中↔英智能互译 & 原语言润色**：自动识别划词语言双向互译，或按 `学术专业 / 自然流畅 / 简洁精炼 / 礼貌得体` 四种风格就地优化表达（保持原语言不跑偏）。
- **逐词 Diff 对比（`Ctrl+Shift+D`）**：润色完成后点击「对比」，以红删/青增高亮展示每一处词句改动，一眼确认专业术语与原意完整无损。
- **一键回写替换（`Ctrl+Enter`）**：确认满意后直接替回你刚才划词的编辑器、文档或聊天窗口，并在粘贴后**自动还原你原本的剪贴板**，无痕不覆盖。

### 2. 学术精读三件套（专为论文与技术文档设计）
- **PDF 双栏断行自愈**：划词自动缝合论文 PDF 的硬回车与 `algo-` 断词连字符，中文折行无缝拼接；同时智能保护代码块、列表、表格与自然段落。点击原文条「已缝合」徽章可随时切回原始断行。
- **原生矢量 LaTeX & 单击抄源码**：完整渲染 Markdown 表格、代码与矢量数学公式；**单击任意行内或块级公式即可一键复制纯净 `$...$` / `$$...$$` 源码**，框图识公式后直接粘进 Overleaf / Typora / Obsidian。
- **深度思考实时可见**：支持 DeepSeek API（`reasoning_content`）与 DeepSeek 官网账号（`THINK`）的实时流式推理抽屉；思考过程即时展开，正文开始输出时自动优雅折叠，彻底告别空白等待。

### 3. 会干活的桌面大肥鱼 & 高颜值插件外观
- **拖放直接投喂**：把任意截图、论文图表或一段文字**直接拖到桌面大肥鱼身上**，她会亮圈接住并立刻弹出精读浮窗解析或翻译。
- **双击速写 / 速译**：无需先在其他软件划词，**双击桌面大肥鱼**直接呼出速写框——随手打一句中文秒出地道英文或学术改写。
- **三套专属皮肤 + 自由排印**：内置 **海盐肥鱼 Ocean / 晨汐宣纸 Paper / 深海墨夜 Ink**（支持跟随系统明暗）；浮窗 `Aa` 气泡与设置中心支持思源宋体、思源黑体、楷体、仿宋、等宽及全部本机字体，字号（12–24px）、行距与四种浮窗装饰（**扒窗探头 / 透明立绘 / 海汐极简 / 纯净无图**）**实时生效、无需手动保存**。

<table>
  <tr>
    <td width="46%" align="center">
      <img src="docs/images/v3-ink-night.png" alt="深海墨夜夜读主题与中文润色 Diff" />
      <br /><sub><b>深海墨夜 Ink</b>（夜读护眼 · 中文逐字级 Diff · 扒窗探头）</sub>
    </td>
    <td width="54%" align="center">
      <img src="docs/images/v3-settings.png" alt="设置中心 v3.0 实时预览与自动版本检查" />
      <br /><sub><b>设置中心</b>（实时排印预览 · 即改即生效 · 自动版本核对）</sub>
    </td>
  </tr>
</table>

### 4. 更多实用能力
- **双通道连接**：同时支持 OpenAI 兼容 API（DeepSeek Flash / V4 Pro 等）与内置 WebView2 **DeepSeek 官网账号**登录（会话独立 DPAPI 加密持久化）。
- **屏幕识字 / 框图识公式（`Ctrl+Alt+S`）**：本机 Windows OCR 极速划词，或框选公式/曲线图直接调用视觉模型精读。
- **多材料图文专题**：拖拽、粘贴或框选最多 12 份文字与图片联合追问，可选加密保存为长期专题。
- **本地术语本 & 离线朗读**：收藏常用术语与私人笔记（自动高亮并注入翻译偏好，私人笔记留在本机）；一键调用 Windows 本地语音离线朗读原文或选区。

---

## 🐳 桌面上的大肥鱼

安静陪伴、摸头互动、喂一口 token、拖放投喂、双击速写，还能贴到屏幕左右边缘收起探头（所有本地互动均不消耗 API）：

<table>
  <tr>
    <td width="52%" align="center">
      <img src="docs/images/pet-interactions.png" alt="肥鱼待机、摸头和喂食互动" />
      <br /><sub>摸头 · 戳戳 · 吃 token · 拖放投喂</sub>
    </td>
    <td width="48%" align="center">
      <img src="docs/images/edge-peek.gif" alt="左右贴边探头连续动画" />
      <br /><sub>屏幕左右边缘自动收起与滑出探头</sub>
    </td>
  </tr>
</table>

---

## 🚀 开始使用

1. 前往 [Releases](https://github.com/gary1110086/deepseek-dafeiyi-translator/releases/latest) 下载 `DaFeiYi-Windows-x64-v3.1.0.zip` 并完整解压。
2. 直接双击 **`大肥译.exe`** 启动——**开机自启、桌面快捷方式、开始菜单入口**全部内置在 **「设置 → 触发与陪伴」** 中一键开关，告别繁琐脚本。
3. 打开 **设置 → 连接与模型**，填写自己的 API Key 或使用应用内 DeepSeek 官网登录；想先零配置体验可点击左下角 **「体验划词示例」**。

> **运行环境**：Windows 10 / 11 x64，[.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（官网模式需 Edge WebView2 Runtime，Win11 通常已预装）。无 Electron / Python / Node.js 依赖。

### 快捷键一览

| 快捷键 | 功能 |
|---|---|
| `Ctrl + Alt + D` | 全局取词翻译（冲突自动静默顺延，可在设置自定义） |
| `Ctrl + Alt + V` | 翻译剪贴板内容 |
| `Ctrl + Alt + S` | 屏幕 OCR 识字 / 框选公式与图表 |
| `Ctrl + 1 / 2 / 3` | 浮窗内秒切 `译 / 解 / 润` 模式 |
| `Ctrl + D` | 快速循环切换翻译方向（`中↔英 / →英 / →中`） |
| `Ctrl + Shift + D` | 润色模式下开关「逐词 Diff 对比」 |
| `Ctrl + Shift + S` / `Ctrl + Shift + A` | 浮窗内一键切换「联网」/「Agent」重跑当前解释 |
| `Ctrl + Enter` | 一键回写替换原窗口选区（自动还原原剪贴板） |
| `Ctrl + P` / `Ctrl + E` | 固定浮窗 / 切换紧凑与沉浸展开视图 |
| `Ctrl + S` / `Ctrl + Shift + C` | 收藏术语 / 复制双语 |
| `Esc` | 收起浮窗或关闭气泡 |

---

## 🔒 隐私与数据安全

- **零开发者凭证**：源码与发行包绝不含任何个人 API Key、会话或历史；仓库内置 `.gitleaks.toml` 防泄露规则。
- **本机加密存储**：API Key、官网会话、历史记录（最近 30 条完整对话）、术语本与阅读专题均保存在 `%LOCALAPPDATA%\LightTranslate\`，并由当前 Windows 账户 DPAPI 加密保护；覆盖升级无损保留全部数据。
- **按需发送**：文字 OCR 与朗读均在本机离线运行；只有你主动触发翻译/润色/识图/拖放投喂时才会向你配置的服务发送内容。

---

## 🛠️ 从源码构建与测试

大肥译采用清晰的 **五层单向依赖 .NET 8 WPF 架构**（详见 [docs/repository-layout.md](docs/repository-layout.md)）：

```text
DaFeiYi.Core  ←  DaFeiYi.Storage  ←  DaFeiYi.Providers  ←  DaFeiYi.Platform  ←  DaFeiYi.Desktop
                                                                               (tests/DaFeiYi.Tests)
```

```powershell
# 编译 Release 版本
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1

# 运行全部自动化测试（静默离屏，零桌面闪屏，无需 API Key）
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1

# 生成带 SHA-256 清单的发布包
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1 -OutputDirectory .\outputs\release-v3.1.0 -Test
```

---

## 📄 许可与致谢

- 源码基于 [MIT License](LICENSE) 开源；第三方库、字体与美术素材许可详见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) 与 [Assets/Whale/ASSET_LICENSE.md](Assets/Whale/ASSET_LICENSE.md)。
- 桌面肥鱼动画灵感源自 **DeepSeek Harness 的 dafeiyu 桌宠插件** 并采用了 [dsh-pet](https://github.com/PC2005-cloud/dsh-pet) 动画素材，感谢原作者与画师的精彩创作。本项目为独立开发的非官方工具，与 DeepSeek 无官方隶属关系。
