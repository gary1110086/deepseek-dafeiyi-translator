using System;
using System.Collections.Generic;
namespace LightTranslate {
 internal static class ProductLanguage {
  internal const string Version="1.3.0";
  internal static string Interface="zh-CN";
  internal static bool IsMostlyChinese(string text) {
   if(string.IsNullOrEmpty(text)) return false;
   int han=0,letters=0;
   foreach(char c in text) {
    if((c>='\u3400'&&c<='\u9fff')||(c>='\uf900'&&c<='\ufaff')) { han++; letters++; }
    else if(char.IsLetter(c)) letters++;
   }
   return han>0&&han*10>=letters*3;
  }
  internal static string EffectiveTarget(Settings s,string source,string mode) {
   if(mode=="polish") return "source";
   if(s.TargetLanguage=="en"||s.TargetLanguage=="ja"||s.TargetLanguage=="zh-CN") return s.TargetLanguage;
   return mode=="translate"&&IsMostlyChinese(source)?"en":"zh-CN";
  }
  internal static string Output(Settings s) { return OutputFor(s,null,null); }
  internal static string OutputFor(Settings s,string source,string mode) {
   if(mode=="polish") return "";
   string target=EffectiveTarget(s,source,mode);
   if(target=="en") return "\nOutput language: English. Translate into natural, idiomatic English and explain in English. This language choice overrides any other output-language instruction; preserve technical terms and LaTeX.";
   if(target=="ja") return "\n回答语言：日语。翻译成自然地道的日语，解释也使用日语。这一语言选择优先于其他输出语言要求；保留专业术语和 LaTeX。";
   return "";
  }
  internal static string PolishDirective(string style) {
   if(style=="academic") return "\n风格要求：学术专业——措辞严谨、客观精准，适合论文、技术文档与报告。";
   if(style=="concise") return "\n风格要求：简洁精炼——删除冗余与重复，表达紧凑直接、重点突出。";
   if(style=="polite") return "\n风格要求：礼貌得体——温和专业、清晰有礼，适合工作沟通与邮件消息。";
   return "\n风格要求：自然流畅——修正语病与生硬措辞，让表达更清晰地道、易读。";
  }
  internal static string TargetShort(string code) { return code=="en"?"→英":code=="zh-CN"?"→中":code=="ja"?"→日":"中↔英"; }
  internal static string TargetName(string code) { return T(code=="en"?"译为英文 (→英)":code=="zh-CN"?"译为简体中文 (→中)":code=="ja"?"译为日语 (→日)":"中↔英 智能互译"); }
  internal static string PolishStyleName(string style) { return T(style=="academic"?"学术专业":style=="concise"?"简洁精炼":style=="polite"?"礼貌得体":"自然流畅"); }
  internal static readonly Dictionary<string,string> English=new Dictionary<string,string> {
   {"用于提问","Use for question"},{"原图仅在本次提问或已保存专题中保留","Original image is available in the current question or a saved topic"},
   {"这次提问","Quick question"},{"本次内容","Question inputs"},{" 项内容"," items"},{"添加文字","Add text"},{"添加图片","Add images"},{"添加选中文字","Add selected text"},{"粘贴图片","Paste image"},
   {"保存为专题","Save as topic"},{"保存名称","Save name"},{"新问题","New question"},{"回到提问","Ask a question"},{"图片提问","Image question"},{"文字与图片","Text and images"},
   {"打开已保存的专题…","Open a saved topic…"},{"本次内容未保存为专题","Not saved as a topic"},{"已保存为专题","Saved topic"},
   {"问答自动进入历史；想保留原图和全部材料，可保存为专题。","Questions and answers go into history. Save a topic to keep the original images and all materials."},
   {"正在使用已保存的专题。新增内容会保留在这里。","Using a saved topic. New content will be kept here."},
   {"添加要问的文字或图片，然后直接提问。不需要新建或命名对话。","Add text or images and ask directly. No need to create or name a dialog."},
   {"还没有添加内容。\n选中文字，或拖入、粘贴一张图片，然后回到浮窗提问。","No content yet.\nAdd selected text, or drag or paste an image, then ask in the popup."},
   {"把选中的文字用于这次提问","Use selected text for this question"},{"选择、拖入或粘贴图片，检查后再添加","Select, drag or paste images; check them before adding"},
   {"查看这次提问的文字和图片；保存为专题是可选的","View this question's text and images; saving as a topic is optional"},
   {"问问这些内容…  Enter 发送","Ask about this content… Enter to send"},{"会发送这里添加的文字和图片","Sends the text and images added here"},
   {"用于：","For: "},{"添加后再输入问题；现在不会发送图片。重复图片会自动略过。","Add these images, then ask; nothing is sent now. Duplicate images are skipped."},
   {"图片预览","Image preview"},{"没有待加入的图片，可取消后重新选择。","No images left. Cancel and select again."},
   {"请使用 PNG、JPEG 或 BMP 图片，一次最多 4 张。","Use PNG, JPEG or BMP images, up to four at a time."},
   {"请求已取消","Request cancelled"},{"本次阅读","Current reading"},
   {"材料已移除 · 原追问历史已清空","Material removed · saved turns reset"},{"材料已清空","Materials cleared"},
   {"请先选中文字，或从图片文件、剪贴板加入材料。","Select text or add an image from a file or clipboard."},
   {"剪贴板没有可用图片，或图片无法加入。请复制图片后重试。","No usable clipboard image. Copy an image and try again."},
   {"请先加入阅读材料，再提问。","Add reading materials before asking."},{"问题须为非空且最多 6000 字符。","Enter a question of 1–6000 characters."},
   {"正在连接，结果会逐步显示…","Connecting; the answer will appear gradually…"},
   {"正在理解阅读材料 · 关闭浮窗可取消","Reading materials · close the popup to cancel"},{"正在理解阅读材料","Reading materials"},
   {"没有返回完整回答，请重试。","No complete answer returned. Try again."},
   {"回答未保存 · 材料和之前的追问已保留，请重试或复制回答。","Answer not saved · materials and saved turns kept. Retry or copy this answer."},
   {"请求已取消 · 材料仍保留","Request cancelled · materials kept"},{"请求未完成：","Request incomplete: "},
   {"未完成 · 材料仍保留，可重试","Incomplete · materials kept for retry"},{"无法连接 API，请检查网络、代理和接口地址。","Cannot connect to API. Check network, proxy and endpoint."},
   {"无法读取阅读对话，原文件已保留。请恢复有效备份后重新打开。","Reading data could not be loaded. The original file was kept. Restore a valid backup and reopen."},
   {"阅读对话文件无法读取，当前禁止保存。原文件已保留。","Reading data could not be loaded; saving is disabled. The original file was kept."},
   {"阅读对话保存失败，之前的材料和历史已保留，请重试。","Reading dialog could not be saved. Previous materials and turns were kept. Try again."},
   {"阅读文字合计最多 24000 字符。","Reading text is limited to 24000 characters in total."},{"每个对话最多 12 份材料。","Each dialog holds up to 12 materials."},
   {"每个对话最多 4 张图片、合计 12 MiB。","Each dialog holds up to four images, totaling 12 MiB."},
   {"最多保存 8 个阅读对话。","You can save up to eight reading dialogs. Clear and rename an old dialog to reuse it."},
   {"请加入非空文字。","Add some text."},{"请先新建阅读对话或加入材料。","Create a reading dialog or add materials first."},
   {"阅读对话名称最多 64 字符。","Dialog names are limited to 64 characters."},
   {"无法加入图片。请使用有效的 PNG、JPEG 或 BMP，文件不超过 16 MiB、像素不超过 3200 万。","Use a valid PNG, JPEG or BMP under 16 MiB and 32 megapixels."},
   {"处理后的图片超过 6 MiB，请裁小后再加入。","Processed image exceeds 6 MiB. Crop it and try again."},
   {"加入","Add"},{"阅读对话","Reading dialog"},{"图片 +","Image +"},{"改名","Rename"},{"移除","Remove"},{"文字","Text"},{"图片","Image"},
   {"加入图片","Add image"},{"图片文件","Image file"},{"剪贴板图片","Clipboard image"},{"加入材料后，在下方提问","Add materials, then ask below"},
   {"加入阅读对话；不会立即发送","Add to reading dialog; nothing is sent yet"},
   {"使用指南","Getting started"},{"从第一次划词，到顺手阅读。","From your first selection to a comfortable reading workflow."},
   {"使用模式","Mode"},{"已暂停","Paused"},{"阅读工具","Reading tools"},{"记录与收藏","History & terms"},
   {"更新与关于","Updates & about"},{"当前版本","Current version"},{"检查更新","Check for updates"},{"保存设置并更新","Save & update"},
   {"发现新版","New version available"},{"已是最新版本","You're up to date"},{"下载更新","Downloading update"},
   {"更新程序，保留你的阅读积累。","Update the app and keep your reading history."},
   {"更新只替换程序。API 配置、官网登录、历史、术语收藏和自选背景继续保留；桌面快捷方式与开机启动也保留。","Updates replace program files only. API settings, website login, history, terms, custom backgrounds, desktop shortcuts and startup preferences remain."},
   {"点击检查更新。检查只连接公开 GitHub，不发送个人配置。","Check for updates from public GitHub. Personal settings are never sent."},
   {"暂时无法检查更新。当前版本仍可使用，也可打开下载页。","Could not check for updates. Keep using this version or open the download page."},
   {"正在下载与校验，完成后会重启应用…","Downloading and verifying. The app will restart when ready…"},
   {"更新未完成，当前程序与本地数据保留。可重试或打开下载页。","Update did not complete. The current app and local data remain. Retry or open the download page."},
   {"旧版首次升级：下载新版、完整解压，运行安装脚本即可覆盖更新，无需先卸载。新版以后可在这里完成更新。","First upgrade from an older version: download and extract the new package, then run its installer without uninstalling. Future updates can run here."},
   {"选中 → 小按钮","Selection → button"},{"选中 → 自动翻译","Selection → auto translate"},{"剪贴板 → 自动翻译","Clipboard → auto translate"},
   {"识别模式","Mode"},{"翻译方向","Direction"},{"仅陪伴","Companion"},{"剪贴板","Clipboard"},{"自动","Automatic"},{"点击","Button"},{"连接","Connection"},{"官网账号","Website account"},
   {"暂停自动识别","Pause recognition"},{"恢复自动识别","Resume recognition"},{"显示桌面肥鱼","Show desktop whale"},{"退出大肥译","Quit DaFeiYi"},
   {"单击肥鱼：切换模式与打开功能\n按住拖动：放置肥鱼 · 右键：同一菜单","Click: modes and tools\nHold and drag: move · Right-click: same menu"},
   {"单击任何部位或右键打开模式与功能；按住拖动放置。互动动作也可从菜单中选择。","Click anywhere or right-click for modes and tools. Hold and drag to move. Play interactions from the menu."},
   {"浮窗翻译 · 应用内登录","Popup translation · sign in here"},
   {"在应用内官网登录并返回浮窗，即可划词翻译。账号过期或需要验证时，再打开登录窗口。","Sign in inside this app and return to the popup to translate selections. Reopen this window when your session expires or needs verification."},
   {"浮窗翻译：在上面的应用内窗口登录 → 检查连接 → 完成登录并返回。关闭账号窗口后登录会保留。","Sign in here → check connection → return to popup. Closing the account window keeps your login."},
   {"浏览器辅助 · 独立使用","Browser helper · separate session"},{"在 Chrome / 浏览器打开官网","Open website in Chrome / browser"},
   {"优先打开 Chrome，未安装时使用默认浏览器。这里的登录不会同步到大肥译，适合检查官网是否能正常打开或在浏览器中直接聊天。","Opens Chrome when installed, otherwise your default browser. Its login is separate from DaFeiYi. Use it to check the website or chat directly."},
   {"已请求打开浏览器；浮窗翻译仍需在应用内登录。","Browser launch requested. Popup translation still needs an in-app login."},
   {"浏览器未能打开，可手动访问 https://chat.deepseek.com/","Could not open the browser. Visit https://chat.deepseek.com/ manually."},
   {"官网登录会话由 Windows 在本机加密保存，重开或本地浏览器资料丢失时恢复；不保存密码。","Windows encrypts your website session locally for reopening and browser storage recovery. Passwords are not saved."},
   {"大肥译","DaFeiYi"},{"大肥译设置","DaFeiYi settings"},{"读懂一点，陪你久一点","Understand more. Keep a little company."},
   {"连接与模型","Connection"},{"划词与快捷键","Selection & keys"},{"阅读外观","Reading"},{"桌面肥鱼","Companion"},
   {"选择官网账号或 API，随时切换。","Use your website account or API. Switch anytime."},{"决定什么时候出现、什么时候翻译。","Choose when to appear and when to translate."},
   {"让内容清楚，让肥鱼柔和地陪你。","Clear text, a gentle companion."},{"大小、动作和贴边探头，都在这里。","Size, motion and peeking from screen edges."},
   {"朗读","Read"},{"停止","Stop"},{"朗读原文","Read source"},{"朗读回答","Read answer"},{"朗读选中部分","Read selection"},{"停止朗读","Stop reading"},
   {"语音","Voice"},{"语速","Speed"},{"自动按语言","Automatic by language"},{"慢速","Slow"},{"正常速度","Normal"},{"快速","Fast"},
   {"左键朗读选中回答或原文；右键选择语音与语速","Read selected answer text or source; right-click for voice and speed"},
   {"没有可朗读的文字；公式与链接地址会略过。","No readable text. Formulas and link addresses are skipped."},
   {"未找到中文语音，请在 Windows 设置中安装中文语音。","No Chinese voice found. Install one in Windows Settings."},
   {"未找到英文语音，请在 Windows 设置中安装英文语音。","No English voice found. Install one in Windows Settings."},
   {"所选语音不可用，请右键重新选择语音。","Selected voice unavailable. Right-click to choose another."},
   {"本机朗读暂时不可用，请稍后重试。","Local reading unavailable. Try again shortly."},
   {"翻译","Translate"},{"解释","Explain"},{"润色","Polish"},{"历史","History"},{"最近","Recent"},{"复制","Copy"},{"设置","Settings"},{"设置…","Settings…"},
   {"中↔英 智能互译","Auto ZH ↔ EN"},{"译为简体中文 (→中)","To Chinese (→ZH)"},{"译为英文 (→英)","To English (→EN)"},{"译为日语 (→日)","To Japanese (→JA)"},
   {"自然流畅","Natural"},{"学术专业","Academic"},{"简洁精炼","Concise"},{"礼貌得体","Polite"},
   {"优化选中文字 · 保持原语言","Optimize selected text in its original language"},
   {"优化选中文字 · Ctrl+3；右键切换风格","Optimize text · Ctrl+3; right-click for style"},
   {"左键切换翻译方向；右键选择全部语言","Click to switch direction; right-click for all languages"},
   {"优化与润色风格","Polish style"},{"润色提示词","Polish instructions"},{"自定义快捷键","Custom shortcuts"},
   {"快捷键自动回退时不弹启动提示","Silence startup notice when a shortcut auto-falls back"},
   {"保存并开始使用","Save & use"},{"测试 API 连接","Test API"},{"检查官网连接","Check website"},{"读取模型","Load models"},
   {"使用官网账号 / 登录","Use website / sign in"},{"接口地址","API endpoint"},{"模型","Model"},{"图片理解模型","Image model"},
   {"深度思考 · 适合复杂解释","Deep thinking · complex questions"},{"深度思考 · 适合复杂问题，等待可能更久","Deep thinking · may take longer"},
   {"尚未检查 · 使用应用内的官网窗口登录，外部浏览器登录不会同步到这里。","Not checked. Sign in inside this app; external browser sessions are separate."},
   {"凭证由 Windows 加密，只保存到这台电脑的当前用户账户。","Windows encrypts your key for this user on this computer."},
   {"官方：https://api.deepseek.com，也支持兼容服务的 /v1 地址。","Official: https://api.deepseek.com. Compatible /v1 services are also supported."},
   {"Flash 适合日常阅读；Pro 可用于复杂解释。也可填写兼容服务模型。","Flash for everyday reading; Pro for complex explanations. Custom compatible models are accepted."},
   {"框图与公式使用此模型。DeepSeek 官方 Flash 支持图片；Pro 不支持。图片请求使用当前 API Key 并按个人账号计费。","Crops and formulas use this model. DeepSeek Flash supports images; Pro does not. Image requests use your API key and account billing."},
   {"你的设置保存在本机","Settings stay on this computer"},{"点击小按钮","Click the button"},{"自动显示结果","Automatic results"},{"剪贴板自动翻译","Translate clipboard"},
   {"选中后出现「译 / 解」，点击才请求","Select text, then click Translate / Explain / Polish"},{"选中后稍作停顿，自动开始翻译","Select text and pause to translate"},
   {"复制新文字后自动显示译文；忽略本工具复制的内容","Translate newly copied text; ignore copies from this app"},{"仅陪伴 · 关闭划词与剪贴板自动翻译","Companion only · no automatic translation"},
   {"触发方式","Trigger"},{"点击才翻译，或选择自动模式；官网和 API 都在肥鱼浮窗显示回答。","Click to translate or use automatic mode. Website and API answers share the same popup."},
   {"桌面伴侣","Companion"},{"桌面常驻大肥鱼娘","Keep the whale on the desktop"},
   {"小巧","Small"},{"标准","Medium"},{"大一点","Large"},{"减少动态","Reduce motion"},{"大小与动态","Size & motion"},
   {"减少动态会保留状态表情，并停止连续动画和空闲小动作。","Keep status expressions without looping or idle motion."},
   {"贴边探头：拖到左右屏幕边缘后自动收起，鼠标靠近出来","Peek at the left or right edge; approach to bring her back"},{"空闲时隐藏状态文字，鼠标靠近或工作时再显示","Hide idle captions; show on approach or while working"},
   {"正在思考 · 原来的肥鱼","Thinking · original whale"},{"气鼓鼓 · 举手肥鱼","Angry · hands up"},{"自选图片","Custom image"},{"纯色 · 专注阅读","Plain · focused reading"},
   {"选择图片…","Choose image…"},{"背景浓度","Background strength"},{"阅读背景 · 点击展开更换","Reading background"},{"先看懂，\n再往下读。","Understand first.\nThen read on."},
   {"紧凑行距","Compact"},{"舒适行距","Comfortable"},{"宽松行距","Spacious"},{"字号与行距","Text size & spacing"},{"结果窗口 Aa 也能直接调整；长文自动加强文字遮罩。","Adjust with Aa in the popup too. Long answers automatically strengthen the text backdrop."},
   {"翻译时参考我保存的常用译法","Use my preferred terminology"},{"只附加本段匹配的术语与常用译法；收藏解释和个人笔记保持本地。","Only matching preferred terms are sent. Saved explanations and notes stay local."},
   {"阅读排版与术语助手","Typography & terminology"},{"翻译提示词","Translation instructions"},{"解释提示词","Explanation instructions"},{"定制翻译与解释风格","Custom instructions"},
   {"对指定软件启用复制取词","Copy fallback for selected apps"},{"软件进程名称","Process names"},{"填写进程名称，逗号分隔，可带 .exe","Comma-separated process names; .exe is optional"},
   {"直接读不到选区时尝试 Ctrl+C，会更新剪贴板。只对这里列出的软件启用。","If direct selection access fails, try Ctrl+C. This updates the clipboard only in the apps listed here."},
   {"取词兼容与屏幕识字","Compatibility & screen capture"},
   {"屏幕识字","Screen capture"},{"文字识别","Text OCR"},{"框图 / 公式","Image / formula"},{"解释公式","Explain formula"},{"分析图表","Analyze chart"},{"识别并翻译","Read & translate"},
   {"选中的原文 · 可以直接修正","Selected text · edit if needed"},{"截图问题 · 可补充你想问的内容","Image question · add what you want to know"},{"例如：这一步为什么成立？","For example: why does this step follow?"},
   {"重新选择","Select again"},{"仅发送框选区域给当前连接。官网失败不会自动切换 API；API 图片理解使用 Flash。","Only this crop goes to your selected service. Website failures never switch to API. API images use Flash."},
   {"检查官网 / 登录","Check website / sign in"},{"重试这次请求","Retry this request"},{"完成登录 · 返回浮窗","Done signing in · return"},
   {"DeepSeek 官网账号","DeepSeek website account"},{"在这里登录；翻译、解释和追问仍显示在大肥译浮窗","Sign in here; answers and follow-ups stay in the DaFeiYi popup"},
   {"首次使用请登录官网，完成后检查连接并返回浮窗。","Sign in, check the connection, then return to the popup."},{"检查连接","Check connection"},{"刷新官网","Refresh website"},{"导出连接诊断","Export diagnostics"},
   {"选中原文","Selected text"},{"问问这段…  Enter 发送","Ask about this…  Enter to send"},{"收藏术语","Save term"},{"术语收藏","Saved terms"},{"保存","Save"},{"取消","Cancel"},{"删除","Delete"},
   {"语言与首次体验","Language & getting started"},{"界面语言","Interface language"},{"保存后重启应用生效；回答语言独立设置。","Restart after saving to apply. Answer language is independent."},
   {"翻译与回答语言","Translation & answer language"},{"官网和 API 都使用这个语言；术语与公式保留。","Applies to website and API answers. Terms and formulas are preserved."},
   {"体验划词示例","Try selection demo"},{"打开最新版本下载","Get the latest release"},{"启动体验","Getting started"},
   {"选中下面的一段英文，再点翻译。不用登录，也不会请求 API。","Select some English text below, then click Translate. This local demo needs no login or API request."},
   {"先选中文字，试试划词的感觉。","Select some text to try the workflow."},{"这是内置示例译文，未请求 AI。","This is a built-in sample, with no AI request."},{"选择连接方式","Choose connection"},{"开始陪伴","Start companion"},
   {"打开结果窗口","Open result"},{"翻译剪贴板","Translate clipboard"},{"历史记录 · 最近 30 条","History · last 30"},{"仅陪伴 · 关闭划词","Companion only"},
   {"摸摸头","Pat head"},{"喂一口 token","Feed a token"},{"动作预览","Preview actions"},{"大小","Size"},{"收起桌面鱼娘","Hide desktop companion"},
   {"API · 使用你的 API Key","API · your API key"},{"API 模型 · 使用 API Key","API models · your key"},{"DeepSeek 官网 · 登录账号","DeepSeek website · sign in"},
   {"下一次请求使用","Use for the next request"},{"关闭 · Esc","Close · Esc"},{"固定浮窗 · Ctrl+P","Pin window · Ctrl+P"},{"复制原文","Copy source"},{"复制双语 · Ctrl+Shift+C","Copy both · Ctrl+Shift+C"},{"复制译文","Copy answer"},
   {"复制译文；右键可复制原文 / 双语","Copy answer; right-click for source / both"},
   {"字号","Text size"},{"官网账号 · 回答仍显示在肥鱼浮窗","Website account · answers stay in the popup"},{"屏幕识字 / 截图翻译 · Ctrl+Alt+S","Capture / image translation · Ctrl+Alt+S"},
   {"展开 / 收起原文","Expand / collapse source"},{"展开阅读 · Ctrl+E","Expand reading · Ctrl+E"},{"收回紧凑窗口","Compact window"},{"恢复默认排版","Reset typography"},{"打开术语收藏","Open saved terms"},
   {"按住这里移动 · Esc 收起","Drag here to move · Esc to hide"},{"收藏术语 · Ctrl+S；右键打开术语本","Save term · Ctrl+S; right-click for termbook"},{"最近 30 条历史记录 · 关闭后仍保留","Last 30 results · saved across restarts"},
   {"清空历史记录","Clear history"},{"点击切换：小按钮 / 自动翻译 / 剪贴板 / 仅陪伴","Switch: button / automatic / clipboard / companion"},{"点击模式","Button mode"},{"自动模式","Automatic mode"},{"剪贴板模式","Clipboard mode"},{"陪伴模式","Companion mode"},
   {"由你的 DeepSeek API 提供","Using your DeepSeek API"},{"管理连接…","Manage connection…"},{"自动模式等待时间","Automatic delay"},{"行距","Line spacing"},
   {"选中一段文字，开始理解。","Select some text to start understanding."},{"重新生成 · Ctrl+R","Retry · Ctrl+R"},{"阅读排版 · 字号与行距","Typography · size & spacing"},{"阅读排版 · 自动保存","Typography · auto-saved"},
   {"喂一口 token · 本地互动","Feed a token · local interaction"},{"空闲时隐藏状态文字","Hide idle captions"},{"角色素材暂不可用，右键仍可使用翻译功能","Companion artwork unavailable; right-click for translation"},{"译","Tr"},{"贴边探头","Edge peeking"},{"阅读就绪","Ready to read"},
   {"大肥译 · 收藏术语","DaFeiYi · saved terms"},{"大肥译 · 术语收藏","DaFeiYi · termbook"},{"我的常用译法","My preferred translation"},{"我的笔记","My notes"},
   {"搜索术语、解释或笔记…","Search terms, explanations or notes…"},{"收藏以后，理解就留在这里。","Save a term to find it here later."},{"收藏独立保存 · 解释与笔记留在本机","Terms are separate from history · explanations and notes stay local"},{"术语","Term"},{"确认删除","Confirm deletion"},{"编辑","Edit"},
   {"大肥译 · 屏幕识字","DaFeiYi · screen capture"},{"正在本机识字…  Esc 退出","Recognizing locally…  Esc to exit"},{"大肥译 · 官网账号管理","DaFeiYi · website account"},
   {"正在本机识字… 可切换「框图 / 公式」 · Esc 退出","Recognizing locally… switch to Image / formula · Esc to exit"},{"未识别到文字，可切换「框图 / 公式」理解图片。","No text found. Switch to Image / formula to understand the image."},{"拖选文字；Shift + 拖动框选区域 · Esc 退出","Drag over text; Shift + drag to select a region · Esc to exit"},{"拖动框选公式、曲线或示意图，预览后点击处理；不会自动上传整屏。","Drag a region around a formula, chart or diagram. Preview it, then submit; the whole screen is never uploaded."},
   {"官网账号 ⌄","Website ⌄"},{"选中原文 · 下划线可看收藏","Selected source · click underlined saved terms"},
   {"官网正在加载，请稍后检查连接。","Website loading. Check again shortly."},{"需要登录或重新验证。完成后点击「检查连接」。","Sign in or complete verification, then check the connection."},{"页面尚未就绪，请完成验证或刷新官网。","Page not ready. Complete verification or refresh."},{"官网有未发送的文字，已为你保留；请先发送或清空。","Your unsent website draft is preserved. Send or clear it first."},{"未找到发送控件，请刷新后重试；可导出不含个人内容的诊断。","Send control not found. Refresh and retry, or export private-content-free diagnostics."},{"官网页面已就绪。返回浮窗即可翻译、解释和追问。","Website ready. Return to the popup to translate, explain and follow up."},
   {"正在检查官网连接…","Checking website…"},{"官网连接正常，回答已返回肥鱼浮窗。","Website connected. Answer returned to the popup."},
   {"已复制双语","Copied source and answer"},{"已复制译文","Copied answer"},{"已复制原文","Copied source"},{"剪贴板忙，请稍后再试","Clipboard busy. Try again shortly."},
   {"屏幕识字：Ctrl+Alt+S，可拖选图片中的文字，Shift+拖动框选。识别原文可修改；仅把选中文字交给所选模型。\n本机 OCR 语言：","Ctrl+Alt+S: select recognized text, or switch to Image / formula. Preview and edit before sending.\nLocal OCR languages: "}
  };
  internal static string T(string text) { string value; return Interface=="en"&&text!=null&&English.TryGetValue(text,out value)?value:text; }
 }
}
