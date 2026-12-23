# 图片拖放、粘贴与多选预览 v1.2.1

2026-10-11：本机开发版增加明确的图片预览与整批加入流程，继续沿用原有阅读对话、登录和朗读。

## 使用

- PNG、JPEG、BMP 图片文件可拖进结果浮窗或阅读材料窗口。未固定的浮窗在按住鼠标拖动时继续显示，完成外部点击后仍正常收起。
- 在浮窗提问框按 Ctrl+V 或使用粘贴命令，可预览剪贴板图片。普通文字仍使用标准粘贴，不改动已输入的问题。
- 「图片 + → 图片文件」支持一次选择最多四张；菜单的剪贴板图片也先打开预览。
- 预览中可移除不需要的图片。「加入对话」一次保存整批，随后在浮窗提问才发送。取消、关闭或 Esc 取消预览不会加入材料。重复图片自动略过。
- 容量或保存失败保留完整预览供移除和重试，之前的材料、追问和编号不变。切换或新建对话会关闭旧预览，旧按钮不能给新对话加入图片。
- 长按 Esc 取消预览的同一按键不会关闭回答浮窗或取消进行中的请求；松开后再按 Esc 保持正常收起行为。

限制沿用既有阅读对话：每个对话最多 4 张图，合计 12 MiB；源文件每张最多 16 MiB、3200 万像素，导入后最长边 2048 像素、每张 PNG 最多 6 MiB。本次没有添加 URL 下载或整屏自动采集。

## 验证

共 **175 passed, 0 failed**：

| 检查 | 通过 | 报告 |
|---|---:|---|
| 自检，含事务批量导入及既有多图传输 | 99 | outputs/image-ingest-final/build/self-test.txt |
| 图片预览、拖放、粘贴与生命周期 | 18 | outputs/image-ingest-final/image-ui-verified/image-ingest-test.txt |
| 阅读对话浮窗 | 17 | outputs/image-ingest-final/reading-ui-final/reading-dialog-test.txt |
| 朗读浮窗 | 14 | outputs/image-ingest-final/speech-ui-final/speech-ui-test.txt |
| 原有阅读与术语 | 8 | outputs/image-ingest-final/old-reading-ui-final/reading-test.txt |
| 原有窗口生命周期及真实输入 | 7 | outputs/image-ingest-final/window-ui-verified/window-test.txt |
| 更新与个人资料保护 | 12 | outputs/image-ingest-final/updater-final/update-test.txt |

模型 RED 91/8 → GREEN 99/0；新界面 RED 0/13 → GREEN 13/0。补充保存失败、全部移除、实际粘贴命令检查后 GREEN 15/0。生命周期审核复现 RED 15/3，修复后 GREEN 18/0；随后复现持有 Esc 的路由事件 RED 17/1，最终 GREEN 18/0。规格与质量审核最终均通过。

真实拖放来自另一个仅包含生成图形的 WPF 测试进程，目标使用正式输入观察器和轮询计时器，设置及阅读文件隔离。粘贴测试使用注入的生成图片及实际 WPF Paste 命令，不读取个人剪贴板；命令可执行状态查询不读取剪贴板。既有窗口测试恢复其暂存的剪贴板对象。本次未发送新的真实模型请求，官网/API 传输未改动；未进行整机重启或扬声器播放。

最终补丁为 Esc 路由守卫；随后重新运行完整自检、全部图片加入测试和原有窗口生命周期测试。阅读、朗读与更新报告来自同次最终构建前仅缺该守卫的构建。

本次仅本机安装、归档，未发布公共发行版。包为 outputs/image-ingest-final/DaFeiYi-Windows-x64-v1.2.1.zip，含 SHA256SUMS.txt 与逐项清单。

安装结果 updated / 1.2.1；已安装 EXE 文件版本 1.2.1.0，SHA-256 为 191199AEDB25AC8D79F4AA0BB6C878B28772C0C5000E3AFB5D55BC995BCFEF67，与最终构建及包一致。131 个包文件包含清单，130 个清单条目均与安装位置逐项一致。设置与 reading-dialogs.dat 的更新前后哈希相同，桌面及开机启动快捷方式仍指向安装位置。重开真实程序的进程为 39096，启动回执 sessionSaved 为 true；证据见 outputs/image-ingest-final/installed-verification.json。
