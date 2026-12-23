# 本机朗读 v1.1.4 验证

2026-10-10：已构建、审核、测试并安装到当前 Windows 用户的 `Programs/LightTranslate/轻译.exe`。本次为本机开发版，未发布 GitHub 发行版。

## 使用

- 浮窗左键「朗读」：优先读回答选区，否则读原文；播放中点击停止。
- 右键：朗读原文／回答／选区、停止、自动或已安装语音、慢速／正常／快速。
- 语音和速度自动保存，改变偏好停止当前播放。隐藏释放语音引擎，再打开时按需创建。
- 新原文、图片、更换正在朗读的回答、开始请求和退出均停止旧播放。生成中的回答和图片占位文字不朗读。
- Windows 本机纯文本语音合成，不请求模型，不保存音频或朗读文本。回答去除 Markdown、链接地址和公式。缺少语音或合成失败显示独立提示，不覆盖翻译状态。

## 证据

最终构建：`outputs/read-aloud-final/build/轻译.exe`。共 **113 passed, 0 failed**：

| 检查 | 通过 | 报告 |
|---|---:|---|
| 自检，含真实 System.Speech 内存 PCM WAV 合成 | 73 | `outputs/read-aloud-final/build/self-test.txt` |
| 朗读浮窗、取消、偏好与旧设置窗口合并 | 14 | `outputs/read-aloud-final/speech-ui/speech-ui-test.txt` |
| 原有阅读界面、排版和术语 | 8 | `outputs/read-aloud-final/reading-ui/reading-test.txt` |
| 新宿主/浏览器进程登录持久化与注销 | 6 | `outputs/read-aloud-final/session-persistence/session-persistence-test.txt` |
| 更新与个人资料保护 | 12 | `outputs/read-aloud-final/updater/update-test.txt` |

后端和浮窗分别完成规格审核与代码质量审核，均通过。RED 证据保存在 `outputs/read-aloud-engine/self-test-red.txt`、`outputs/read-aloud-ui-red/ui/speech-ui-test.txt` 和 `outputs/read-aloud-ui-review-red/ui/speech-ui-test.txt`。

## 安装

包：`outputs/read-aloud-final/DaFeiYi-Windows-x64-v1.1.4.zip`。包清单 130 个文件逐项校验通过。EXE SHA-256：`2B267E600EA5F3D9487B5137BC5FA7C41FCEB3F0C4E9B376DDD2411A23A75633`。

更新结果 `outputs/read-aloud-final/install/update-result.json` 为 `updated / 1.1.4`。已安装 EXE 文件版本 `1.1.4.0`，哈希与最终构建相同；更新前后个人设置文件哈希相同。桌面和开机启动快捷方式仍指向安装位置。实际应用重开后 `installed-startup-receipt.json` 记录 `version: 1.1.4`、`sessionSaved: true`，没有要求重新输入账号。

自动语音测试未播放扬声器声音；验证了真实合成输出以及注入假引擎的实际浮窗控制逻辑。本次未进行整机重启。连续阅读会话仅解释概念，未实现。
