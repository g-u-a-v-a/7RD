using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Automation;

namespace WhaleDesk {
 // Presentation only. The owning panel retains the controls and their handlers.
 internal sealed class ToolPage : DockPanel {
  readonly StackPanel sections=new StackPanel();
  internal readonly ScrollViewer Reader;
  internal ToolPage(Panel host,string title,TextBlock status=null,Button stop=null){
   host.Children.Add(this);
   NightPage.Theme(this);
   Resources[typeof(CheckBox)]=Resources["ToolCheck"];
   Resources[typeof(ComboBox)]=Resources["ToolPicker"];
   SetResourceReference(BackgroundProperty,"Canvas");
   SetResourceReference(TextBlock.ForegroundProperty,"Ink");
   if(status!=null){
    var footer=new DockPanel{Margin=new Thickness(4)};
    SetDock(footer,Dock.Bottom);Children.Add(footer);
    if(stop!=null){SetDock(stop,Dock.Left);footer.Children.Add(stop);}
    status.SetResourceReference(StyleProperty,"Feedback");
    status.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
    AutomationProperties.SetName(status,"本頁狀態");
    var messages=new ScrollViewer{Content=status,MaxHeight=96,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    footer.Children.Add(messages);
    var feedback=status as Toolbox.StatusText;
    if(feedback!=null)feedback.Viewer=messages;
   }
   Reader=new ScrollViewer{Content=sections,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
   Children.Add(Reader);
   NightPage.Label(sections,title,"Ink","Section").FontSize=20;
  }
  internal StackPanel Section(string title,bool danger=false){
   var content=Card(sections,danger);
   NightPage.Label(content,title,danger?"Danger":"Accent","Section").FontSize=16;
   return content;
  }
  internal static StackPanel Card(Panel parent,bool danger=false){
   var content=new StackPanel();
   var card=new Border{CornerRadius=new CornerRadius(9),Padding=new Thickness(12,6,12,10),
    Margin=new Thickness(5,5,9,6),BorderThickness=new Thickness(1),Child=content};
   card.SetResourceReference(Border.BackgroundProperty,"Surface");
   card.SetResourceReference(Border.BorderBrushProperty,danger?"Danger":"Divider");
   parent.Children.Add(card);
   return content;
  }
  internal WrapPanel Danger(string effect){
   var bar=new WrapPanel();
   bar.Resources[typeof(Button)]=Resources["Destructive"];
   Section("危險操作 · "+effect,true).Children.Add(bar);
   return bar;
  }
  internal static void Summary(FrameworkElementFactory text){
   text.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
   text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.NoWrap);
   text.SetBinding(ToolTipProperty,new Binding("Text"){RelativeSource=RelativeSource.Self});
  }
  internal static void List(Panel section,ListBox list,string empty,string field=null,BindingBase detail=null){
   list.SetResourceReference(Control.BackgroundProperty,"Canvas");
   list.SetResourceReference(Control.ForegroundProperty,"Ink");
   list.SetResourceReference(Control.BorderBrushProperty,"Divider");
   list.SetResourceReference(ItemsControl.ItemContainerStyleProperty,"ToolItem");
   ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
   if(list.ItemTemplate==null){
    var text=new FrameworkElementFactory(typeof(TextBlock));
    text.SetBinding(TextBlock.TextProperty,field==null?new Binding():new Binding(field));
    Summary(text);
    list.ItemTemplate=new DataTemplate{VisualTree=text};
   }
   var grid=new Grid();
   grid.Children.Add(list);
   var hint=NightPage.Label(grid,empty,"Muted");
   hint.Margin=new Thickness(10,4,10,4);
   hint.VerticalAlignment=VerticalAlignment.Center;
   hint.IsHitTestVisible=false;
   var style=new Style(typeof(TextBlock));
   style.Setters.Add(new Setter(VisibilityProperty,Visibility.Collapsed));
   var missing=new DataTrigger{Binding=new Binding("HasItems"){Source=list},Value=false};
   missing.Setters.Add(new Setter(VisibilityProperty,Visibility.Visible));
   style.Triggers.Add(missing);hint.Style=style;
   section.Children.Add(grid);
   // Keyboard users can inspect and copy the same value as the row tooltip.
   var full=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,MaxHeight=96,
    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(6)};
   full.SetBinding(DataContextProperty,new Binding("SelectedItem"){Source=list});
   full.SetBinding(TextBox.TextProperty,detail??new Binding(field??"."){Mode=BindingMode.OneWay});
   full.TextChanged+=delegate{full.ScrollToHome();};
   var more=new Expander{Header="查看所選完整內容",Content=full,Margin=new Thickness(4)};
   more.SetResourceReference(Control.ForegroundProperty,"Ink");
   more.SetResourceReference(Control.FocusVisualStyleProperty,"Ring");
   list.SelectionChanged+=delegate{more.Visibility=list.SelectedIndex<0?Visibility.Collapsed:Visibility.Visible;};
   more.Visibility=list.SelectedIndex<0?Visibility.Collapsed:Visibility.Visible;
   section.Children.Add(more);
  }
 }
}
