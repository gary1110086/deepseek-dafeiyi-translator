using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace LightTranslate {
    public partial class AppController {
        internal ReadingStore Reading, SavedReading;
        internal Window ReadingMaterialsWindow, ReadingImagePreviewWindow;
        internal bool ReadingIsSaved { get { return ReferenceEquals(Reading, SavedReading); } }
        internal Func<BitmapSource> ReadingClipboardImage = delegate { return Clipboard.ContainsImage() ? Clipboard.GetImage() : null; };
        internal Func<IDataObject> ReadingClipboardData = delegate { return Clipboard.GetDataObject(); };
        bool readingFocused, readingRetry, readingEscapeHeld;
        CachedResult readingConversation;
        string readingQuestion = "";

        void InitializeReading(string path) {
            SavedReading = new ReadingStore(path); Reading = new ReadingStore(); Popup.SetReadingSession(null);
            Popup.JoinReadingRequested += JoinReadingCurrent; Popup.ReadingMaterialsRequested += OpenReading; Popup.ReadingPictureRequested += ReadingPictureMenu;
            Popup.ReadingImagesDropped += PrepareReadingData; Popup.ReadingPasteImage = TryPasteReadingImage; Popup.ReadingPreviewEscape = delegate { return HandleReadingPreviewEscape(true); };
            if (SavedReading.IsReadOnly) Popup.SetBusy(false, SavedReading.LoadError);
        }
        void ReadingPictureMenu() {
            var menu = new ContextMenu();
            menu.Items.Add(Ui.Item("图片文件", ChooseReadingFile)); menu.Items.Add(Ui.Item("剪贴板图片", ImportReadingClipboard));
            menu.PlacementTarget = Popup.ReadingStrip; menu.IsOpen = true;
        }
        bool TryPasteReadingImage() {
            try { var data = ReadingClipboardData(); if (!ReadingImageData.HasImages(data)) return false; PrepareReadingData(data); return true; }
            catch { ReadingNotice("剪贴板没有可用图片，或图片无法加入。请复制图片后重试。"); return true; }
        }
        bool ExistingReadingPreview() { if (disposed) return true; if (ReadingImagePreviewWindow == null) return false; ReadingImagePreviewWindow.Activate(); return true; }
        internal void ChooseReadingFile() {
            if (ExistingReadingPreview()) return;
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp", Multiselect = true, Title = ProductLanguage.T("加入图片") };
            if (d.ShowDialog(Popup) == true) PrepareReadingFiles(d.FileNames);
        }
        internal void ImportReadingFile(string path) { PrepareReadingFiles(new[] { path }); }
        internal void ImportReadingClipboard() { if (ExistingReadingPreview()) return; try { PrepareReadingBitmap(ReadingClipboardImage()); } catch { ReadingNotice("剪贴板没有可用图片，或图片无法加入。请复制图片后重试。"); } }
        internal void PrepareReadingFiles(string[] paths) {
            if (ExistingReadingPreview()) return;
            try { if (paths == null || paths.Length == 0 || paths.Length > ReadingStore.MaxImages || !paths.All(ReadingImageData.IsImageFile)) throw new ArgumentException("请使用 PNG、JPEG 或 BMP 图片，一次最多 4 张。"); ShowReadingImagePreview(paths.Select(ReadingImageImport.FileImage).ToList()); }
            catch (Exception e) { ReadingNotice(e.Message); }
        }
        internal void PrepareReadingBitmap(BitmapSource bmp) { if (ExistingReadingPreview()) return; try { ShowReadingImagePreview(new List<ImageRequest> { ReadingImageImport.BitmapImage(bmp) }); } catch (Exception e) { ReadingNotice(e.Message); } }
        internal void PrepareReadingData(IDataObject data) { if (ExistingReadingPreview()) return; try { ShowReadingImagePreview(ReadingImageData.Decode(data)); } catch (Exception e) { ReadingNotice(e.Message); } }
        void ShowReadingImagePreview(List<ImageRequest> images) {
            if (disposed || images.Count == 0) return;
            if (Reading.IsReadOnly) { ReadingNotice(Reading.LoadError); return; }
            bool fresh = !readingFocused; var targetStore = Reading; var active = Reading.Active; string targetId = active == null ? null : active.Id;
            if (!Popup.IsVisible) ShowPopup();
            ReadingImagePreviewView view = null;
            view = new ReadingImagePreviewView(images, fresh || !ReadingIsSaved ? ProductLanguage.T("这次提问") : ProductLanguage.T(active.Title), batch => {
                if (disposed || ReadingImagePreviewWindow != view) return;
                var cur = Reading.Active;
                if (Reading != targetStore || (cur == null ? null : cur.Id) != targetId) { CloseReadingImagePreview(); ReadingNotice("提问已切换，请重新选择要添加的图片。"); return; }
                if (ChangeReading(delegate { if (fresh) PrepareQuickReading(); Reading.AddImages(batch); }, "图片已添加 · 输入问题后才发送")) CloseReadingImagePreview();
            });
            ReadingImagePreviewWindow = view; view.Owner = Popup; view.EscapeCancelled += delegate { readingEscapeHeld = true; };
            view.Closed += delegate { if (ReadingImagePreviewWindow == view) ReadingImagePreviewWindow = null; };
            view.Show(); Native.Clamp(view); view.Activate();
        }
        internal bool HandleReadingPreviewEscape(bool down) { if (!down) { readingEscapeHeld = false; return false; } if (ReadingImagePreviewWindow != null) { readingEscapeHeld = true; CloseReadingImagePreview(); } return readingEscapeHeld; }
        void CloseReadingImagePreview() { var v = ReadingImagePreviewWindow; ReadingImagePreviewWindow = null; if (v != null) v.Close(); }

        internal void JoinReadingCurrent() {
            if (selectedImage != null) JoinReadingImage(selectedImage);
            else if (!string.IsNullOrWhiteSpace(selected)) JoinReadingText(selected);
            else { ReadingNotice("请先选中文字，或从图片文件、剪贴板加入材料。"); OpenReading(); }
        }
        void PrepareQuickReading() { if (!readingFocused && ReadingIsSaved) Reading = new ReadingStore(); readingFocused = true; }
        void LeaveReading() { readingFocused = false; Popup.SetReadingSession(null); }
        internal void JoinReadingText(string text) { ChangeReading(delegate { PrepareQuickReading(); Reading.AddText(text); }, "文字已添加 · 输入问题后才发送"); }
        internal void JoinReadingImage(ImageRequest image) { ChangeReading(delegate { PrepareQuickReading(); Reading.AddImage(image); }, "图片已添加 · 输入问题后才发送"); }
        internal void RemoveReading(string id) { ChangeReading(delegate { Reading.Remove(id); }, "材料已移除 · 原追问历史已清空"); }
        internal void ClearReading() { ChangeReading(Reading.Clear, "材料已清空"); }
        internal void NewReading(string title) { ChangeReading(delegate { Reading = new ReadingStore(); readingFocused = true; if (!string.IsNullOrWhiteSpace(title)) { SavedReading.Create(title); Reading = SavedReading; } }, "新的提问 · 不会加入之前的专题"); }
        internal void SwitchReading(string id) { ChangeReading(delegate { SavedReading.Activate(id); Reading = SavedReading; readingFocused = true; }, "已打开专题 · 新内容会添加到这个专题"); }
        internal string SuggestedReadingTitle() {
            var a = Reading.Active; string v = a == null ? "" : a.Turns.Count > 0 ? a.Turns[0].Question : a.Materials.Count > 0 ? a.Materials[0].Text : "";
            v = (v ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            return v.Length == 0 ? ProductLanguage.T("图片提问") : v.Length > 32 ? v.Substring(0, 32) : v;
        }
        internal void SaveReading() { RenameReading(SuggestedReadingTitle()); }
        internal void RenameReading(string title) {
            try {
                int before = Reading.Version; var prev = Reading;
                if (!ReadingIsSaved) { SavedReading.Import(Reading.Active, title); Reading = SavedReading; readingFocused = true; }
                else Reading.Rename(title);
                if ((before != Reading.Version || prev != Reading) && request != null) { CancelRequest(); readingRetry = false; ShowReadingAnswer(); Popup.SetBusy(false, "专题已保存 · 进行中的请求已取消，之前提问仍保留"); }
                RefreshReading();
            } catch (Exception e) { ReadingNotice(e.Message); }
        }
        bool ChangeReading(Action change, string message) {
            var prev = Reading; bool prevFocus = readingFocused;
            try {
                int before = Reading.Version; change(); bool changed = before != Reading.Version || prev != Reading || (!prevFocus && readingFocused);
                if (changed) { readingConversation = null; CloseReadingImagePreview(); selectionVersion++; pendingAt = 0; CancelRequest(); readingRetry = false; Popup.SetRecovery(false, false); ShowReadingAnswer(); }
                else { Chip.Hide(); ShowPopup(); }
                RefreshReading(); if (request == null) Popup.SetBusy(false, !changed ? "内容已添加 · 本次未重复加入" : message);
                return true;
            } catch (Exception e) { Reading = prev; readingFocused = prevFocus; ReadingNotice(e.Message); var p = ReadingImagePreviewWindow as ReadingImagePreviewView; if (p != null) p.SetNotice(e.Message); return false; }
        }
        void RefreshReading() { Popup.SetReadingSession(readingFocused ? Reading.Active : null, ReadingIsSaved); var w = ReadingMaterialsWindow as ReadingMaterialsView; if (w != null) w.Refresh(); }
        void ReadingNotice(string text) { Popup.SetBusy(request != null, text); var w = ReadingMaterialsWindow as ReadingMaterialsView; if (w != null) w.SetNotice(text); Chip.Hide(); ShowPopup(); }
        internal void ShowReadingAnswer() {
            if (request != null) { ShowPopup(); return; }
            readingFocused = true; var active = Reading.Active; string source = ReadingIsSaved && active != null ? active.Title : ProductLanguage.T("这次提问");
            readingRetry = active != null && active.Turns.Count > 0; readingQuestion = readingRetry ? active.Turns[active.Turns.Count - 1].Question : "";
            Popup.SetSource(source); Popup.SetReadingSession(active, ReadingIsSaved); Popup.SelectMode("explain"); Popup.SetRecovery(false, false);
            Popup.SetBusy(false, Reading.IsReadOnly ? Reading.LoadError : ProductLanguage.T("加入材料后，在下方提问"));
            Popup.SetAnswer(active != null && active.Turns.Count > 0 ? ReadingNames.Transcript(active) : ProductLanguage.T("添加要问的文字或图片，然后直接提问。不需要新建或命名对话。"));
            Chip.Hide(); bool place = !Popup.IsVisible; ShowPopup(); if (place) Native.Place(Popup, anchor);
        }
        internal void OpenReading() {
            if (!readingFocused) { selectionVersion++; pendingAt = 0; CancelRequest(); readingRetry = false; Popup.SetRecovery(false, false); Reading = new ReadingStore(); readingConversation = null; readingFocused = true; }
            if (ReadingMaterialsWindow != null) { if (request == null) ShowReadingAnswer(); RefreshReading(); ReadingMaterialsWindow.Activate(); return; }
            if (request == null) ShowReadingAnswer();
            var w = new ReadingMaterialsView(this); ReadingMaterialsWindow = w; w.Closed += delegate { if (ReadingMaterialsWindow == w) ReadingMaterialsWindow = null; }; w.Show(); w.Activate();
        }
        void RecordReadingAnswer(Settings snapshot, string question, string answer) {
            if (readingConversation == null || readingConversation.Turns.Count >= 6) {
                var sb = new StringBuilder(question); var mat = snapshot.ReadingContext;
                foreach (var item in mat.Materials) {
                    sb.Append("\n\n").Append(ReadingNames.Label(mat.Materials, item)).Append(": ").Append(item.Image == null ? item.Text : ProductLanguage.T("原图仅在本次提问或已保存专题中保留"));
                    if (sb.Length >= 6000) break;
                }
                string text = sb.ToString(); if (text.Length > 6000) text = text.Substring(0, 6000);
                readingConversation = cache.Store(snapshot, text, "explain", answer);
            } else cache.AppendFollowup(readingConversation, question, answer);
            Popup.SetRecent(cache.Recent);
        }
        internal async Task ReadingAskAsync(string question) {
            question = (question ?? "").Trim(); var material = Reading.Snapshot();
            if (material == null || material.Materials.Count == 0) { ReadingNotice("请先加入阅读材料，再提问。"); return; }
            if (question.Length == 0 || question.Length > ReadingStore.MaxQuestionChars) { ReadingNotice("问题须为非空且最多 6000 字符。"); return; }
            if (Reading.IsReadOnly) { ReadingNotice(Reading.LoadError); return; }
            selectionVersion++; pendingAt = 0; CancelRequest(); readingRetry = true; readingQuestion = question;
            var snapshot = settings.Copy(); snapshot.Image = null; snapshot.ReadingContext = material;
            if (material.Materials.Exists(x => x.Image != null) && snapshot.Service != "web") snapshot.Model = snapshot.VisionModel;
            readingFocused = true; Chip.Hide(); Popup.SetReadingSession(Reading.Active, ReadingIsSaved);
            Popup.SetSource(ReadingIsSaved ? material.Title : ProductLanguage.T("这次提问")); Popup.SetProvider(ServiceProfile.Label(snapshot));
            Popup.SetRecovery(false, false); Popup.SelectMode("explain");
            Popup.SetAnswer(ProductLanguage.T("正在连接，结果会逐步显示…")); Popup.SetBusy(true, "正在理解阅读材料 · 关闭浮窗可取消"); ShowPopup();
            Orb.SetStatus("thinking", "正在理解阅读材料", 0);
            await StreamToPopupAsync(
                snapshot, question, "reading", null,
                id => !disposed && generation.IsCurrent(id) && Reading.Version == material.Version,
                null,
                (answer, seconds) => {
                    Popup.SetAnswer(answer); Popup.SetBusy(false, string.Format("完成 · {0:0.0} 秒", seconds));
                    try { Reading.Complete(question, answer); RecordReadingAnswer(snapshot, question, answer); RefreshReading(); Popup.SetAnswer(ReadingNames.Transcript(Reading.Active)); }
                    catch { Popup.RestoreFollowQuestion(question); Popup.SetRecovery(true, false); Popup.SetBusy(false, "回答未保存 · 材料和之前的追问已保留，请重试或复制回答。"); }
                    Orb.SetStatus("success", "完成，看看结果吧", 5000);
                },
                () => Popup.SetBusy(false, "请求已取消 · 材料仍保留"),
                (partial, msg) => {
                    Popup.RestoreFollowQuestion(question);
                    Popup.SetAnswer((partial.Length > 0 ? partial + "\n\n" : "") + ProductLanguage.T("请求未完成：") + ProductLanguage.T(msg));
                    Popup.SetBusy(false, "未完成 · 材料仍保留，可重试"); Popup.SetRecovery(true, snapshot.Service == "web");
                    Orb.SetStatus("error", "没有取得完整回答", 5000);
                }
            );
        }
    }
}
