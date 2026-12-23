using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LightTranslate {
    internal sealed class WelcomeView : Window {
        internal readonly TextBox Sample; internal readonly TextBlock Result; internal readonly Button Translate;
        internal WelcomeView(Action settings, Action companion) {
            Title = ProductLanguage.T("启动体验"); Width = 530; Height = 480; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var root = Ui.Rows(false, true, false);
            var header = new DockPanel(); var close = Ui.Button("×", Close, false); DockPanel.SetDock(close, Dock.Right); header.Children.Add(close); header.Children.Add(WhaleTheme.Portrait(52));
            var name = Ui.Text(ProductLanguage.T("大肥译"), 23, "#DEE8F4"); name.Margin = new Thickness(12, 8, 0, 0); header.Children.Add(name); Ui.Row(root, header, 0);
            var content = new StackPanel { Margin = new Thickness(0, 22, 0, 0) }; content.Children.Add(Ui.Text(ProductLanguage.T("选中下面的一段英文，再点翻译。不用登录，也不会请求 API。"), 13, "#AEBFD3"));
            Sample = new TextBox { Text = "A crystal lattice is a periodic arrangement of points in space.", IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 16, Margin = new Thickness(0, 16, 0, 12), Padding = new Thickness(12), MinHeight = 76 };
            content.Children.Add(Sample);
            Translate = Ui.Button("翻译", delegate { Result.Text = Sample.SelectedText.Trim().Length == 0 ? ProductLanguage.T("先选中文字，试试划词的感觉。") : (ProductLanguage.Interface == "en" ? "A crystal lattice is a periodic arrangement of points in space.\n\n" : "晶格是空间中周期性排列的点阵。\n\n") + ProductLanguage.T("这是内置示例译文，未请求 AI。"); }, true);
            Translate.HorizontalAlignment = HorizontalAlignment.Left; content.Children.Add(Translate);
            Result = Ui.Text("", 14, "#DEE8F4"); Result.Margin = new Thickness(0, 12, 0, 0); content.Children.Add(Result);
            Ui.Row(root, new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 1);
            var footer = new WrapPanel { Margin = new Thickness(0, 15, 0, 0) };
            footer.Children.Add(Ui.Button("选择连接方式", delegate { Close(); if (settings != null) settings(); else new SettingsView(Settings.Load(Settings.DefaultPath), v => v.Save(Settings.DefaultPath)).Show(); }, true));
            var pet = Ui.Button("开始陪伴", delegate { Close(); if (companion != null) companion(); }, false); pet.Margin = new Thickness(10, 0, 0, 0); footer.Children.Add(pet);
            Ui.Row(root, footer, 2); Ui.Frame(this, root, 22);
            Loaded += delegate { Height = Math.Min(Height, SystemParameters.WorkArea.Height - 32); };
            KeyDown += delegate (object s, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };
        }
    }

    internal sealed class GettingStartedPanel : StackPanel {
        static string L(string zh, string en) { return ProductLanguage.Interface == "en" ? en : zh; }
        internal GettingStartedPanel(Action demo, Action<string> navigate) {
            Card("01", L("先试一次，不用登录", "Try it first, without signing in"), L("内置示例只在本机展示译文。选中一句英文，体验选区与翻译按钮。", "The built-in example runs locally. Select an English sentence to try the workflow."), L("体验划词示例", "Try selection demo"), demo);
            Card("02", L("连接你的 DeepSeek", "Connect your DeepSeek account"), L("官网账号：在应用打开的窗口登录，检查连接后返回。API：填写自己的 Key。两种方式都在同一个肥鱼浮窗显示回答。", "Website: sign in inside the app, check the connection, then return. API: enter your own key. Both show answers in the same whale popup."), L("设置连接方式", "Set up connection"), delegate { navigate("连接与模型"); });
            Card("03", L("双向互译与一键润色", "Bidirectional translation & polish"), L("默认中↔英智能互译，也可在浮窗一键切换译为中文/英文/日语。选中草稿点击「润色」，直接优化表达并支持右键切换风格。", "Auto ZH↔EN by default, with 1-click direction switch in the popup. Click Polish to refine selected text in its original language; right-click for styles."), L("调整划词与快捷键", "Adjust selection & shortcuts"), delegate { navigate("划词与快捷键"); });
            var q = new StackPanel();
            Faq(q, L("怎样朗读单词或回答？", "Read a word or answer aloud?"), L("浮窗点「朗读」读原文；先选中回答的一部分则读选区。播放中再点停止。右键可读整段回答、选择本机语音和语速，偏好自动保存。隐藏浮窗或开始新请求会停止。", "Click Read for the source, or select part of the answer first. Click again to stop. Right-click for the whole answer, voices and speed."));
            Faq(q, L("划词没反应？", "No selection button?"), L("先确认不是「仅陪伴」或暂停状态。部分 PDF、图片和软件不提供文字选区：复制后按剪贴板快捷键，或按屏幕识字快捷键框选屏幕。", "Check that capture is not paused and Companion mode is off. Copy and use the clipboard shortcut, or capture the screen."));
            Faq(q, L("浏览器登录了，为什么不能翻译？", "Signed in in Chrome, but cannot translate?"), L("Chrome 与应用内官网窗口的登录是独立的。请在「连接与模型」打开应用内登录，完成验证并检查连接后返回。", "Chrome and the app have separate sessions. Sign in inside Connection & models, verify and check readiness."));
            Faq(q, L("怎么让浮窗消失、留下或变小？", "Hide, pin or resize the popup?"), L("未固定的浮窗点击其他软件会收起，Esc 也可关闭；点图钉可保持显示，拖动边缘缩放，Aa 调整字号行距。", "An unpinned popup hides on outside clicks or Esc. Pin to keep visible, drag edges to resize, or use Aa for typography."));
            Faq(q, L("复制什么就会翻译什么吗？", "Does every copy get translated?"), L("仅剪贴板模式会自动翻译新复制内容；点击模式只有点击按钮才发送。", "Only Clipboard mode auto-translates copies; Button mode sends only when clicked."));
            Children.Add(new Expander { Header = L("遇到问题？这里先看一眼", "Quick answers"), Content = q, IsExpanded = false, Margin = new Thickness(0, 8, 0, 16) });
            var upd = Ui.Button(L("前往检查更新", "Check updates"), delegate { navigate("更新与关于"); }, false); upd.HorizontalAlignment = HorizontalAlignment.Left; Children.Add(upd);
            var note = Ui.Text(L("更新保留本机登录、配置、最近 30 条历史、术语和背景。", "Updates preserve login, settings, 30 recent results, terms and backgrounds."), 11, "#AEBFD3"); note.Margin = new Thickness(0, 10, 0, 0); Children.Add(note);
        }
        void Card(string number, string title, string detail, string label, Action action) {
            var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) }); row.ColumnDefinitions.Add(new ColumnDefinition());
            var badge = Ui.Text(number, 14, "#8CD3DF"); badge.Margin = new Thickness(0, 2, 0, 0); row.Children.Add(badge);
            var text = new StackPanel(); Grid.SetColumn(text, 1); row.Children.Add(text);
            var h = Ui.Text(title, 15, "#DEE8F4"); h.FontWeight = FontWeights.SemiBold; text.Children.Add(h);
            var d = Ui.Text(detail, 12, "#AEBFD3"); d.Margin = new Thickness(0, 7, 0, 10); text.Children.Add(d);
            var btn = Ui.Button(label, action, false); btn.HorizontalAlignment = HorizontalAlignment.Left; text.Children.Add(btn);
            Children.Add(new Border { Background = Ui.Brush("#101E32"), BorderBrush = Ui.Brush("#2A4058"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 10), Child = row });
        }
        static void Faq(StackPanel parent, string title, string answer) {
            var text = Ui.Text(answer, 12, "#AEBFD3"); text.Margin = new Thickness(8, 8, 8, 12);
            parent.Children.Add(new Expander { Header = title, Content = text, Margin = new Thickness(0, 7, 0, 0) });
        }
    }

    internal sealed class UpdatePanel : StackPanel {
        internal Func<CancellationToken, Task<ReleaseUpdate>> Checker = AppUpdates.Check;
        internal Func<ReleaseUpdate, Action<long, long>, CancellationToken, Task<PreparedUpdate>> Downloader = AppUpdates.Prepare;
        internal Action<PreparedUpdate> Installer = AppUpdates.Install;
        internal readonly TextBlock Status; internal readonly Button CheckButton, InstallButton;
        readonly CancellationTokenSource cancellation = new CancellationTokenSource(); readonly Action save;
        ReleaseUpdate latest; bool busy;

        internal UpdatePanel(Action saveBeforeInstall) {
            save = saveBeforeInstall;
            Children.Add(Ui.Text(ProductLanguage.T("当前版本") + "  " + ProductLanguage.Version, 18, "#8CD3DF"));
            var note = Ui.Text(ProductLanguage.T("更新只替换程序。API 配置、官网登录、历史、术语收藏和自选背景继续保留；桌面快捷方式与开机启动也保留。"), 12, "#AEBFD3"); note.Margin = new Thickness(0, 14, 0, 16); Children.Add(note);
            Status = Ui.Text(ProductLanguage.T("点击检查更新。检查只连接公开 GitHub，不发送个人配置。"), 12, "#DEE8F4"); Children.Add(Status);
            CheckButton = Ui.Button("检查更新", async delegate {
                if (busy) return; busy = true; CheckButton.IsEnabled = false; InstallButton.IsEnabled = false;
                try {
                    using (var t = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token)) { t.CancelAfter(20000); latest = await Checker(t.Token); }
                    if (cancellation.IsCancellationRequested) return;
                    Status.Text = latest.Available ? ProductLanguage.T("发现新版") + " " + latest.Version : ProductLanguage.T("已是最新版本");
                    InstallButton.IsEnabled = latest.Available;
                } catch { if (!cancellation.IsCancellationRequested) Status.Text = ProductLanguage.T("暂时无法检查更新。当前版本仍可使用，也可打开下载页。"); }
                finally { busy = false; CheckButton.IsEnabled = true; }
            }, false); CheckButton.Margin = new Thickness(0, 16, 0, 8); CheckButton.HorizontalAlignment = HorizontalAlignment.Left; Children.Add(CheckButton);
            InstallButton = Ui.Button("保存设置并更新", async delegate {
                if (busy || latest == null || !latest.Available) return; busy = true; CheckButton.IsEnabled = false; InstallButton.IsEnabled = false;
                Status.Text = ProductLanguage.T("正在下载与校验，完成后会重启应用…");
                try {
                    var prepared = await Downloader(latest, delegate (long done, long total) { if (!cancellation.IsCancellationRequested) Status.Text = ProductLanguage.T("下载更新") + " · " + (total > 0 ? (done * 100 / total) + "%" : (done / 1024 / 1024) + " MB"); }, cancellation.Token);
                    if (cancellation.IsCancellationRequested) return;
                    if (save != null) save(); Installer(prepared);
                } catch { if (!cancellation.IsCancellationRequested) { Status.Text = ProductLanguage.T("更新未完成，当前程序与本地数据保留。可重试或打开下载页。"); InstallButton.IsEnabled = true; } }
                finally { busy = false; CheckButton.IsEnabled = true; }
            }, true); InstallButton.IsEnabled = false; InstallButton.HorizontalAlignment = HorizontalAlignment.Left; Children.Add(InstallButton);
            var fb = Ui.Button("打开最新版本下载", delegate { Process.Start(new ProcessStartInfo(AppUpdates.LatestPage) { UseShellExecute = true }); }, false); fb.Margin = new Thickness(0, 16, 0, 0); fb.HorizontalAlignment = HorizontalAlignment.Left; Children.Add(fb);
            var man = Ui.Text(ProductLanguage.T("旧版首次升级：下载新版、完整解压，运行安装脚本即可覆盖更新，无需先卸载。新版以后可在这里完成更新。"), 11, "#AEBFD3"); man.Margin = new Thickness(0, 14, 0, 0); Children.Add(man);
        }
        internal void Cancel() { cancellation.Cancel(); }
    }
}
