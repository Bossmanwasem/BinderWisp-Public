using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Btn=System.Windows.Controls.Button;

internal partial class MainApp {
    sealed class SetPicker : Grid {
        readonly MainApp app;
        readonly bool batch;
        readonly TextBlock caption;
        readonly Btn toggle;
        internal readonly TextBox search;
        internal readonly ListBox results;
        readonly TextBlock summary;
        readonly System.Windows.Controls.Primitives.Popup drop;
        string code="";
        public event Action Changed;
        public string Code {
            get{return code;}
            set{
                code=(value??"").Trim().ToUpperInvariant();UpdateCaption();
                if(Changed!=null)Changed();
            }
        }
        string EmptyText {get{return batch?"Auto-detect each card":"No set selected";}}
        void UpdateCaption(){
            var info=app.sets.Find(code);
            caption.Text=code==""?EmptyText:info==null?code:info.Label;
            toggle.ToolTip=caption.Text;
            System.Windows.Automation.AutomationProperties.SetName(toggle,"Set: "+caption.Text);
        }
        internal SetPicker(MainApp owner,bool forBatch,string initial=""){
            app=owner;batch=forBatch;Name="SetPicker";
            caption=Txt("",14,"#E9E7F5",false);
            var row=new DockPanel();
            var arrow=Txt("\uE70D",12,"#BDBECC");arrow.FontFamily=new FontFamily("Segoe MDL2 Assets");arrow.Margin=new Thickness(9,0,0,0);
            Dock(row,arrow,System.Windows.Controls.Dock.Right);row.Children.Add(caption);
            toggle=new Btn{Content=row,HorizontalContentAlignment=HorizontalAlignment.Stretch,MinHeight=41,
                Padding=new Thickness(12,8,12,8),Background=Ink("#1B2928"),BorderBrush=Ink("#404151")};
            Children.Add(toggle);Code=initial;
            var body=new DockPanel();
            var top=new Grid{Margin=new Thickness(5,5,5,6)};
            search=new TextBox{MinHeight=38,MaxLength=120,Padding=new Thickness(10,6,10,6)};
            System.Windows.Automation.AutomationProperties.SetName(search,"Search set name or code");
            top.Children.Add(search);
            var hint=Txt("Search by set name or code",14,"#9D9FB5");hint.IsHitTestVisible=false;hint.Margin=new Thickness(12,0,0,0);
            top.Children.Add(hint);Dock(body,top,System.Windows.Controls.Dock.Top);
            summary=Txt("",12,"#AAAAC2");summary.Margin=new Thickness(12,6,12,7);Dock(body,summary,System.Windows.Controls.Dock.Bottom);
            results=new ListBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),MaxHeight=260,Focusable=false,
                ItemTemplate=(DataTemplate)app.win.Resources["SetRow"],ItemContainerStyle=app.StyleOf("SetItem"),
                HorizontalContentAlignment=HorizontalAlignment.Stretch,IsTextSearchEnabled=false};
            ScrollViewer.SetHorizontalScrollBarVisibility(results,ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(results,ScrollBarVisibility.Auto);
            VirtualizingStackPanel.SetIsVirtualizing(results,true);
            VirtualizingStackPanel.SetVirtualizationMode(results,VirtualizationMode.Recycling);
            body.Children.Add(results);
            var frame=new Border{Child=body,Background=Ink("#21302F"),BorderBrush=Ink("#524C68"),CornerRadius=new CornerRadius(9),Padding=new Thickness(3),BorderThickness=new Thickness(1)};
            drop=new System.Windows.Controls.Primitives.Popup{PlacementTarget=toggle,Placement=PlacementMode.Bottom,VerticalOffset=3,StaysOpen=false,AllowsTransparency=true,Child=frame};
            Children.Add(drop);
            toggle.Click+=delegate{Open("");};
            toggle.PreviewTextInput+=(o,e)=>{if(!string.IsNullOrWhiteSpace(e.Text)){Open(e.Text);e.Handled=true;}};
            toggle.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Down||e.Key==Key.Up){Open("");e.Handled=true;}};
            search.TextChanged+=delegate{hint.Visibility=Visible(search.Text.Length==0);Filter();};
            drop.Opened+=delegate{search.Focus();Keyboard.Focus(search);search.CaretIndex=search.Text.Length;};
            search.PreviewKeyDown+=(o,e)=>{
                if(e.Key==Key.Escape||e.Key==Key.Tab){drop.IsOpen=false;toggle.Focus();e.Handled=true;return;}
                if(e.Key==Key.Enter){Accept();e.Handled=true;return;}
                if(e.Key==Key.Down||e.Key==Key.Up){
                    results.SelectedIndex=Math.Min(results.Items.Count-1,Math.Max(0,results.SelectedIndex+(e.Key==Key.Down?1:-1)));
                    if(results.SelectedItem!=null)results.ScrollIntoView(results.SelectedItem);
                    e.Handled=true;
                }
            };
            results.PreviewMouseLeftButtonDown+=(o,e)=>{
                var item=ItemsControl.ContainerFromElement(results,e.OriginalSource as DependencyObject) as ListBoxItem;
                if(item!=null){results.SelectedItem=item.Content;Accept();e.Handled=true;}
            };
            Loaded+=delegate{app.SetListChanged+=Reload;};
            Unloaded+=delegate{app.SetListChanged-=Reload;drop.IsOpen=false;};
        }
        void Reload(){UpdateCaption();if(drop.IsOpen)Filter();}
        internal void Open(string text){
            drop.Width=Math.Max(345,ActualWidth);search.Text=text;Filter();drop.IsOpen=true;
        }
        internal void Accept(){
            var choice=results.SelectedItem as SetInfo;
            if(choice==null)return;
            Code=choice.Code;drop.IsOpen=false;toggle.Focus();
        }
        void Filter(){
            var query=search.Text.Trim();var dir=app.sets;
            var rows=new List<SetInfo>();
            if(query==""||batch&&dir.Find(query)==null&&new[]{"auto","auto-detect","auto-detect each card","mixed"}.Contains(query,StringComparer.OrdinalIgnoreCase))
                rows.Add(new SetInfo{Code="",Name=EmptyText});
            var found=dir.Search(query);
            if(query==""){
                var recent=app.cat.Live.OrderByDescending(c=>c.Added).Select(c=>dir.Find(c.Set)).Where(s=>s!=null).Distinct().Take(5).ToList();
                rows.AddRange(recent);
                rows.AddRange(found.Except(recent));
            }else{
                rows.AddRange(found);
                var custom=query.ToUpperInvariant();
                if(!batch&&dir.Find(custom)==null&&SetDirectory.Valid(custom))rows.Add(new SetInfo{Code=custom,Name="Use custom code"});
            }
            results.ItemsSource=rows;
            int index=query==""?rows.FindIndex(r=>r.Code==code):0;
            results.SelectedIndex=rows.Count==0?-1:Math.Max(0,index);
            if(results.SelectedItem!=null)results.ScrollIntoView(results.SelectedItem);
            summary.Text=rows.Count==0?"No matching sets. Try a shorter name.":dir.Count.ToString("N0")+" sets from Scryfall    ·    ↑ ↓ to browse, Enter to select";
        }
    }
}
