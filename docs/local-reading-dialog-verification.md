# 阅读对话 v1.2.0 本机验证

2026-10-11：命名阅读对话支持主动加入文字、图片文件、剪贴板图片和截图预览。一次提问使用当前材料与最近完成的追问；普通翻译继续使用当前选区。

## 使用

- 选中文字后点「加入」；或从肥鱼菜单打开「阅读对话」。
- 浮窗「图片 +」可选择图片文件或剪贴板图片。截图预览也可加入材料，不会立即发送。
- 点材料名称管理缩略图、移除、清空、改名、新建和切换对话；点「返回浮窗提问」在下方输入问题。
- 最多 8 个对话，每个 12 份材料、4 张图片。重复加入不重复保存。材料编号稳定；增加、移除或清空材料会清除旧追问。
- 只有主动加入的材料使用 Windows 当前用户 DPAPI 加密保存至独立 reading-dialogs.dat；重开应用可恢复。普通选区不会自动积累。

## 验证范围

最终构建与报告位于 outputs/reading-dialog-final。官网实测使用生成的红色圆形和蓝色方形，不使用用户截图或已保存的阅读材料。官网识别了 M2、M3 两张图片，并完成保留这批图片和上一轮回答的第二次提问。该检查验证真实上传、发送、回答、清理和下一次请求的连接。

自检验证稳定编号、去重、材料变更、最近追问、快照隔离、事务保存、加密文件重开、损坏文件保护、保存失败与容量边界，并验证 API 请求中的多图原始字节及临时上下文不进入设置。

浮窗检查验证主动加入、图片导入、首问、连续追问、材料移除、取消、切换、保存重开、中英文界面，以及普通翻译、重试和朗读的兼容行为。网站隔离页面验证完整多图确认、移除后的旧确认拒绝、重复附件拒绝、私人草稿保护、隐藏加载标志、清理仅移除自己的附件和清理未完成时阻止下次请求。

登录持久化通过独立宿主及浏览器进程验证，更新程序检查个人资料保护。未进行整机重启；本次自动朗读验证未播放扬声器。第三方网站仍可能因账号过期要求登录，网站页面变化也可能需要更新适配。

本次仅本机安装和打包，未发布公共发行版。

## 最终结果

所有检查通过，共 **165 passed, 0 failed**：

| 检查 | 通过 | 最终报告 |
|---|---:|---|
| 自检、存储与多图请求 | 91 | outputs/reading-dialog-final/build/self-test.txt |
| 阅读对话浮窗 | 17 | outputs/reading-dialog-final/reading-ui/reading-dialog-test.txt |
| 朗读浮窗 | 14 | outputs/reading-dialog-final/speech-ui/speech-ui-test.txt |
| 原有阅读与术语 | 8 | outputs/reading-dialog-final/old-reading-ui/reading-test.txt |
| 网站附件与隐私边界 | 17 | outputs/reading-dialog-final/website-final/website-ui-test.txt |
| 登录进程持久化 | 6 | outputs/reading-dialog-final/session-persistence/session-persistence-test.txt |
| 更新与个人资料保护 | 12 | outputs/reading-dialog-final/updater/update-test.txt |

最终网站修复移除了 FileReader 内容地址的附件所有权推断，避免相同图片内容的私人附件被误判为程序附件。先复现 16 passed / 1 failed，再验证 17 passed / 0 failed；实际网站使用唯一 blob 地址，最终构建两轮提问实测记录为 outputs/reading-dialog-final/live-installed-build/live-reading.txt。

模型、界面和传输分别完成规格与质量审核；最终传输变更也再次通过两项审核。此前未改动的界面、登录和更新检查使用此次最终构建的前一个仅含 FileReader 观察器的构建；最终构建再次运行自检、网站回归和真实网站两轮提问。

安装结果 updated / 1.2.0。当前进程 8960；EXE 文件版本 1.2.0.0，SHA-256：D304C761DB908B173A7B2B09B956FB0D38C613A5B9093A0ECA956E6D2233ABB4。安装程序文件逐项比对 130 项全部相同，包共 131 个文件（含清单）。更新前后设置哈希相同，桌面及开机启动快捷方式目标均保留。重开真实程序的启动回执 sessionSaved 为 true。

安装证据：outputs/reading-dialog-final/installed-verification.json。归档：outputs/reading-dialog-final/DaFeiYi-Windows-x64-v1.2.0.zip；校验和见同目录 SHA256SUMS.txt。
