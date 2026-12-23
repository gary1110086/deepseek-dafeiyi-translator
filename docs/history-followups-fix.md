# 划词追问历史修复

2026-10-11，本机修复，沿用当前 1.2.1 版本，未发布公共发行版。

原问题：普通划词请求只保存首次翻译或解释；追问只进入内存列表。历史入口也只恢复首轮结果，导致关机、重开或切换记录后看不到追问。

现在每条历史保存首轮结果与最多 6 次完成追问。点「历史」可看到追问数量，打开记录后按顺序查看问题和回答，继续提问会带上已保存的上下文。完成追问的记录移到最近位置。失败、空回答和取消的请求不会写入历史。清空或淘汰的记录不会被追问重新写回。旧记录继续兼容；此前没有写入文件的追问无法恢复。

历史仍使用 Windows 当前用户 DPAPI 加密和临时文件替换；首轮缓存答案与追问分开存储，保留原有配置匹配规则。保存失败会显示状态提示，并保留之前的磁盘文件。

## 验证

新增回归先在原实现上复现 `history lost followup transcript after restart`，修复后验证两次追问保存、重开、完整显示、继续请求的上下文、失败请求不污染记录。截图使用合成内容。

最终本地检查共 196 passed、0 failed：

| 检查 | 结果 | 报告位置，相对项目根目录 |
|---|---|---|
| 自检、存储与加密兼容 | 100/0 | outputs/history-fix/build/self-test.txt |
| 浮窗与追问历史重开 | 45/0 | outputs/history-fix/isolated-ui/ui-test.txt |
| 阅读对话 | 17/0 | outputs/history-fix/reading-dialog/reading-dialog-test.txt |
| 朗读 | 14/0 | outputs/history-fix/speech-ui/speech-ui-test.txt |
| 原有阅读交互 | 8/0 | outputs/history-fix/final-reading/reading-test.txt |
| 更新保护 | 12/0 | outputs/history-fix/final-update/update-test.txt |

鼠标交互检查前期出现不同位置的临时失败，复查通过。紧凑浮窗检查调整到现有 FitContent 的 470 高度上限。请求使用本机 API mock 或合成官网传输委托，没有发送付费请求或用户选区。

## 安装

通过托盘「退出大肥译」正常退出后，用更新脚本安装并重新启动。安装的 130 个程序文件逐项匹配发行清单；安装前后 settings.json、history.dat、reading-dialogs.dat、website-session.dat 哈希一致。启动回执 sessionSaved 为 true，进程 Responding 为 true；这些检查不等同于整机重启验证。

安装证据：outputs/history-fix/installed-verification.json。修复包：outputs/history-fix/DaFeiYi-Windows-x64-v1.2.1-history-fix.zip；校验和：outputs/history-fix/SHA256SUMS.txt。

现有工作区含其他任务的未提交改动，本次保留它们。
