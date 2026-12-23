# 大肥译本机恢复记录（2026-10-22）

## 已确认的原因

Windows Defender 在马来西亚时间 00:34:47 检测、00:35:07 隔离已安装的 `轻译.exe` 和开机启动快捷方式。检测名为 `Trojan:Win32/Bearfoos.A!ml`，隔离成功。源码、发行包和用户数据目录仍存在。

检测事件记录的引擎为 `1.1.26090.9`、安全情报为 `1.461.118.0`。本次检查时引擎为 `1.1.26100.4`、安全情报为 `1.461.137.0`。当前引擎重新扫描保留的原版 EXE 和完整发行目录，都报告未发现威胁。

这说明当前本机扫描结果已经不同，不能据此声称微软已确认误报，也不能保证后续引擎永远不会再次拦截。本次不修改 EXE 内容，不关闭实时保护，不添加排除项，也不从隔离区强制放行。

## 发行文件来源与数据保护

- 原版目录：`outputs/quality-v1.2.2-final/`；140 个发行文件 SHA-256 全部符合原清单。
- 原版 EXE SHA-256：`BD9A81070EC9B79A957F5EBE03770CD0BCA9C814C0E34DA760EA5BBE61449280`，与安装目录中保留的清单一致。被隔离文件本体未取出，无法直接比较它的哈希。
- 恢复目录：`outputs/recovery-v1.2.2-20261022/`；保留相同的 EXE，仅更新事务安装脚本及该脚本对应的清单哈希。
- 用户数据继续位于 `%LOCALAPPDATA%\LightTranslate\`。恢复入口在启动前备份并逐一核对顶层数据文件；浏览器资料目录不作为安装目标。
- 本地数据备份在 `%LOCALAPPDATA%\LightTranslateRecovery\`，包含个人资料，不应上传或放进发行包。

## 本次改进

1. `scripts/install/update-install.ps1` 增加显式 `-Repair`：原 EXE 缺失时，只允许对有有效旧安装清单的目录执行修复。普通更新仍拒绝缺失的 EXE。
2. 安装完成后逐一核对发行文件；文件缺失或哈希不符会进入原有回滚流程。
3. `scripts/diagnostics/repair-install.ps1` 提供完整本机恢复流程：确认保护开启、扫描发行目录、备份用户数据、校验与事务安装、扫描安装目录、核对用户数据、恢复快捷方式、启动存活检查。任何扫描错误或检测都停止。
4. 新增实际文件系统回归：缺失 EXE 的显式修复、普通更新拒绝缺失 EXE、拒绝未知安装目录、拒绝损坏包、历史文件保持不变。

修复入口不要求管理员权限来修改 Defender 配置。若当前系统拒绝执行扫描，它会停止并报告错误，不会跳过扫描。

## 验证证据

新增回归先在旧脚本上复现失败；修复后更新／恢复测试为 **15 passed, 0 failed**。原版 EXE、原发行目录的 Defender 自定义诊断扫描均返回 0，输出明确为未发现威胁。

完整 `scripts/verify.ps1` 已完成，退出码 0，16 组检查合计 **324 passed, 0 failed**。包括划词、剪贴板、Windows OCR、桌宠、Markdown／数学排版、阅读对话、图片导入、朗读、官网桥接模拟和更新回滚；没有调用付费 API。编译仍有原先的 SkiaSharp／System.Memory 引用版本警告，运行回归通过。

实际恢复入口已对本机安装执行成功：恢复包和安装目录两次 Defender 扫描都未发现威胁，140 个安装文件校验一致，6 个顶层原有数据文件与修复前逐字节一致。桌面与 Startup 快捷方式都已重建，目标文件存在。

日常程序已于 00:44 启动，运行路径为原安装目录，EXE 哈希保持原值。UI Automation 已观察到可见的“大肥译 · 大肥鱼娘”窗口，保留原来的按钮触发模式。实际 Windows 重启后的开机启动未在本次验证；真实 API／官网登录也不在本次回归范围。

详细原始证据保存在本机忽略目录 `artifacts/recovery-2026-10-22/`，包括完整回归输出、安装校验、数据哈希、进程与可见窗口检查。事务恢复报告和数据备份位于 `%LOCALAPPDATA%\LightTranslateRecovery\20261022-verified-repair\`。

## 参考

- [Microsoft Defender 命令行扫描和返回码](https://learn.microsoft.com/en-us/defender-endpoint/command-line-arguments-microsoft-defender-antivirus)：使用 `-ScanType 3 -DisableRemediation` 的诊断扫描，忽略排除项并将检测结果输出到控制台；不会改变实时保护设置。
- [微软误报分析流程](https://learn.microsoft.com/en-us/defender-endpoint/defender-endpoint-false-positives-negatives)：若持续拦截，保留证据并提交待分析样本，不能把本机扫描通过等同于微软人工结论。
