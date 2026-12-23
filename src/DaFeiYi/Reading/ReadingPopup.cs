using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace LightTranslate {
 public partial class PopupView {
  internal FrameworkElement ReadingStrip { get; private set; }
  TextBlock readingCaption; Button readingMaterials;
  internal event Action JoinReadingRequested,ReadingMaterialsRequested,ReadingPictureRequested;
  void InitializeReadingStrip(Grid grid) {
   var strip=new Grid { Margin=new Thickness(0,0,0,8) }; strip.ColumnDefinitions.Add(new ColumnDefinition()); strip.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
   readingMaterials=Ui.Button("本次内容",delegate { if(ReadingMaterialsRequested!=null) ReadingMaterialsRequested(); },false);
   readingCaption=Ui.Text(ProductLanguage.T("本次内容"),10,"#8CD3DF"); readingCaption.TextTrimming=TextTrimming.CharacterEllipsis; readingCaption.VerticalAlignment=VerticalAlignment.Center;
   readingMaterials.Content=readingCaption; readingMaterials.Padding=new Thickness(7,5,7,5); readingMaterials.Background=Brushes.Transparent; readingMaterials.HorizontalContentAlignment=HorizontalAlignment.Left; strip.Children.Add(readingMaterials);
   var actions=new StackPanel { Orientation=Orientation.Horizontal }; Grid.SetColumn(actions,1); strip.Children.Add(actions);
   var add=Ui.Button("添加文字",delegate { if(JoinReadingRequested!=null) JoinReadingRequested(); },false); add.ToolTip=ProductLanguage.T("把选中的文字用于这次提问");
   var picture=Ui.Button("图片 +",delegate { if(ReadingPictureRequested!=null) ReadingPictureRequested(); },false); picture.ToolTip=ProductLanguage.T("选择、拖入或粘贴图片，检查后再添加");
   foreach(var b in new[]{add,picture}) { b.Padding=new Thickness(8,4,8,4); b.FontSize=10; b.Margin=new Thickness(4,0,0,0); actions.Children.Add(b); }
   ReadingStrip=strip; Ui.Row(grid,strip,5);
  }
  internal void SetReadingSession(ReadingSession session,bool saved=false) {
   bool has=session!=null&&session.Materials.Count>0;
   readingCaption.Text=has?(saved?session.Title:ProductLanguage.T("这次提问"))+" · "+session.Materials.Count+ProductLanguage.T(" 项内容"):ProductLanguage.T("本次内容");
   readingMaterials.ToolTip=ProductLanguage.T("查看这次提问的文字和图片；保存为专题是可选的");
   follow.Tag=ProductLanguage.T(has?"问问这些内容…  Enter 发送":"问问这段…  Enter 发送");
   follow.ToolTip=ProductLanguage.T(has?"会发送这里添加的文字和图片":"继续追问当前内容，Enter 发送");
  }
 }
 internal sealed class ReadingMaterialsView:Window {
  readonly AppController controller; readonly StackPanel materialRows=new StackPanel(); readonly ComboBox sessions=new ComboBox(); readonly TextBox title=new TextBox();
  readonly TextBlock notice=Ui.Text("",11,"#AEBFD3"),heading=Ui.Text("",19,"#F4F1E8"),hint=Ui.Text("",11,"#AEBFD3");
  readonly Button save; readonly FrameworkElement renameRow,chooseRow; bool refreshing;
  internal ReadingMaterialsView(AppController controller) {
   this.controller=controller; Title=ProductLanguage.T("这次提问"); Width=540; Height=480; MinWidth=430; MinHeight=360; Topmost=true; ShowInTaskbar=false;
   ReadingImageData.AttachDrop(this,controller.PrepareReadingData);
   var grid=new Grid { Margin=new Thickness(20) }; foreach(bool flexible in new[]{false,false,true,false}) grid.RowDefinitions.Add(new RowDefinition { Height=flexible?new GridLength(1,GridUnitType.Star):GridLength.Auto });
   var header=new DockPanel { Margin=new Thickness(0,0,0,14) }; var close=Ui.Button("×",Close,false); close.Padding=new Thickness(10,4,10,4); DockPanel.SetDock(close,Dock.Right); header.Children.Add(close); header.Children.Add(heading); Ui.Row(grid,header,0);
   var top=new StackPanel(); var actions=new WrapPanel(); actions.Children.Add(Ui.Button("添加选中文字",controller.JoinReadingCurrent,false)); var image=Ui.Button("添加图片",controller.ChooseReadingFile,false); image.Margin=new Thickness(7,0,0,0); actions.Children.Add(image); var clipboard=Ui.Button("粘贴图片",controller.ImportReadingClipboard,false); clipboard.Margin=new Thickness(7,0,0,0); actions.Children.Add(clipboard); top.Children.Add(actions);
   hint.Margin=new Thickness(0,10,0,10); top.Children.Add(hint);
   sessions.Margin=new Thickness(0,0,0,10); chooseRow=sessions; top.Children.Add(sessions);
   sessions.SelectionChanged+=delegate { if(!refreshing) { var item=sessions.SelectedItem as ComboBoxItem; if(item!=null&&item.Tag is string) controller.SwitchReading((string)item.Tag); } };
   var rename=new Grid { Margin=new Thickness(0,0,0,10),Visibility=Visibility.Collapsed }; rename.ColumnDefinitions.Add(new ColumnDefinition()); rename.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto }); title.MaxLength=ReadingStore.MaxTitleChars; rename.Children.Add(title); var renameSave=Ui.Button("保存名称",delegate { controller.RenameReading(title.Text); rename.Visibility=Visibility.Collapsed; },true); renameSave.Margin=new Thickness(8,0,0,0); Grid.SetColumn(renameSave,1); rename.Children.Add(renameSave); renameRow=rename; top.Children.Add(rename); Ui.Row(grid,top,1);
   var scroll=new ScrollViewer { VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=materialRows }; Ui.Row(grid,scroll,2);
   var bottom=new StackPanel { Margin=new Thickness(0,10,0,0) }; bottom.Children.Add(notice); var controls=new WrapPanel { Margin=new Thickness(0,10,0,0) }; var ask=Ui.Button("回到提问",delegate { controller.ShowReadingAnswer(); Close(); },true); controls.Children.Add(ask);
   save=Ui.Button("保存为专题",delegate { if(controller.ReadingIsSaved) renameRow.Visibility=renameRow.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible; else controller.SaveReading(); },false); save.Margin=new Thickness(8,0,0,0); controls.Children.Add(save);
   var fresh=Ui.Button("新问题",delegate { controller.NewReading(""); },false); fresh.Margin=new Thickness(8,0,0,0); controls.Children.Add(fresh); bottom.Children.Add(controls); Ui.Row(grid,bottom,3);
   Ui.Frame(this,grid,0); Loaded+=delegate { Native.Clamp(this); }; Refresh();
  }
  internal void SetNotice(string text) { notice.Text=ProductLanguage.T(text); }
  internal void Refresh() {
   refreshing=true; var active=controller.Reading.Active; bool saved=controller.ReadingIsSaved;
   heading.Text=saved&&active!=null?active.Title:ProductLanguage.T("这次提问"); Title=heading.Text;
   hint.Text=ProductLanguage.T(saved?"正在使用已保存的专题。新增内容会保留在这里。":"问答自动进入历史；想保留原图和全部材料，可保存为专题。");
   sessions.Items.Clear(); sessions.Items.Add(new ComboBoxItem { Content=ProductLanguage.T("打开已保存的专题…") }); sessions.SelectedIndex=0;
   foreach(var session in controller.SavedReading.Sessions) { var item=new ComboBoxItem { Content=session.Title,Tag=session.Id }; sessions.Items.Add(item); if(saved&&active!=null&&active.Id==session.Id) sessions.SelectedItem=item; }
   chooseRow.Visibility=controller.SavedReading.Sessions.Count>0?Visibility.Visible:Visibility.Collapsed;
   title.Text=active==null?"":active.Title; save.Content=ProductLanguage.T(saved?"改名":"保存为专题"); save.IsEnabled=active!=null&&active.Materials.Count>0; if(!saved) renameRow.Visibility=Visibility.Collapsed; refreshing=false;
   materialRows.Children.Clear();
   if(active==null||active.Materials.Count==0) { var empty=Ui.Text(ProductLanguage.T("还没有添加内容。\n选中文字，或拖入、粘贴一张图片，然后回到浮窗提问。"),13,"#AEBFD3"); empty.Margin=new Thickness(4,20,4,20); materialRows.Children.Add(empty); }
   if(active!=null) foreach(var material in active.Materials) {
    string id=material.Id; var stack=new StackPanel(); var head=new DockPanel(); var remove=Ui.Button("移除",delegate { controller.RemoveReading(id); },false); remove.FontSize=10; remove.Padding=new Thickness(8,4,8,4); DockPanel.SetDock(remove,Dock.Right); head.Children.Add(remove); head.Children.Add(Ui.Text(ReadingNames.Label(active.Materials,material),12,"#8CD3DF")); stack.Children.Add(head);
    if(material.Image==null) { var preview=Ui.Text(material.Text.Length>160?material.Text.Substring(0,160)+"…":material.Text,12,"#F4F1E8"); preview.Margin=new Thickness(0,7,0,0); stack.Children.Add(preview); }
    else { try { stack.Children.Add(new Image { Source=ReadingImageImport.Preview(material.Image),MaxHeight=125,Stretch=Stretch.Uniform,Margin=new Thickness(0,8,0,0),HorizontalAlignment=HorizontalAlignment.Left }); } catch { stack.Children.Add(Ui.Text(ProductLanguage.T("图片预览不可用，请移除后重新添加。"),11,"#AEBFD3")); } }
    materialRows.Children.Add(new Border { Child=stack,Background=Ui.Brush("#17263E"),BorderBrush=Ui.Brush("#294760"),BorderThickness=new Thickness(1),Padding=new Thickness(12),CornerRadius=new CornerRadius(11),Margin=new Thickness(0,0,0,8) });
   }
   int count=active==null?0:active.Materials.Count,turns=active==null?0:active.Turns.Count;
   notice.Text=controller.Reading.IsReadOnly?ProductLanguage.T(controller.Reading.LoadError):string.Format(ProductLanguage.Interface=="en"?"{0} items · {1} questions · {2}":"{0} 项内容 · {1} 次提问 · {2}",count,turns,ProductLanguage.T(saved?"已保存为专题":"本次内容未保存为专题"));
  }
 }
}
