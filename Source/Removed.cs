using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Btn=System.Windows.Controls.Button;

public partial class Catalog {
    static IEnumerable<string> ImageFiles(IEnumerable<Card> entries){
        foreach(var c in entries){
            yield return c.File;
            foreach(var scan in c.ExtraScans)yield return scan.File;
        }
    }

    internal void RemoveEntries(IEnumerable<Card> requested){
        var selected=new HashSet<Card>(requested);
        if(selected.Count==0||!selected.IsSubsetOf(Live))
            throw new InvalidOperationException("The selection changed. Select the cards again.");
        var next=Cards.Select(c=>{
            if(!selected.Contains(c))return c;
            var copy=c.Copy();copy.Removed=true;return copy;
        }).ToList();
        Store(next,false);
    }

    internal int DeleteRemoved(IEnumerable<Card> requested){
        var deleting=new HashSet<Card>(requested);
        if(deleting.Count==0||!deleting.IsSubsetOf(Cards.Where(c=>c.Removed)))
            throw new InvalidOperationException("The selection changed. Select the removed cards again.");

        var previous=Cards;
        var remaining=Cards.Where(c=>!deleting.Contains(c)).ToList();
        var unused=new HashSet<string>(ImageFiles(deleting),StringComparer.OrdinalIgnoreCase);
        unused.ExceptWith(ImageFiles(remaining));
        // Preserve import history so the watched folder can't recreate deleted entries.
        Cards=remaining;
        try{Save();}catch{Cards=previous;throw;}

        // Only unlink generated catalog images after the catalog save succeeds.
        // Never follow a redirected images folder or touch the source document.
        var folder=Path.Combine(Data,"Images");
        int skipped=0;
        foreach(var file in unused){
            if(string.IsNullOrEmpty(file))continue;
            if(!Regex.IsMatch(file,@"\A[a-f0-9]{64}-[1-9][0-9]*\.(png|jpg|bmp)\z")){skipped++;continue;}
            try{
                if(((File.GetAttributes(Data)|File.GetAttributes(folder))&FileAttributes.ReparsePoint)!=0){skipped++;continue;}
                File.Delete(Path.Combine(folder,file));
            }catch(IOException){skipped++;}catch(UnauthorizedAccessException){skipped++;}
        }
        var sources=deleting.SelectMany(c=>new[]{(ScanImage)c}.Concat(c.ExtraScans));
        var kept=remaining.SelectMany(c=>new[]{(ScanImage)c}.Concat(c.ExtraScans)).ToList();
        foreach(var scan in sources){
            if(!unused.Contains(scan.File)||string.IsNullOrEmpty(scan.Source)||Path.GetFileName(scan.Source)!=scan.Source||
               !Regex.IsMatch(scan.File??"",@"\A[a-f0-9]{64}-1\.(png|jpg|bmp)\z")||
               kept.Any(x=>string.Equals(x.Source,scan.Source,StringComparison.OrdinalIgnoreCase)))continue;
            var source=Path.Combine(Inbox,scan.Source);
            try{
                if(!File.Exists(source)||((File.GetAttributes(Inbox)|File.GetAttributes(source))&FileAttributes.ReparsePoint)!=0)continue;
                using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                    if(ScanSharing.Matches(input,null,scan.File.Substring(0,64))){
                        if(File.Exists(source+".other")&&(File.GetAttributes(source+".other")&FileAttributes.ReparsePoint)==0)File.Delete(source+".other");
                        File.Delete(source);
                    }
                }
            }catch(IOException){skipped++;}catch(UnauthorizedAccessException){skipped++;}
        }
        return skipped;
    }
}

internal partial class MainApp {
    bool DeleteRemoved(Window owner,IEnumerable<Card> requested,Action<Window> inspect=null){
        return ConfirmRemoval(owner,requested,true,inspect);
    }
    bool ConfirmRemoval(Window owner,IEnumerable<Card> requested,bool permanent,Action<Window> inspect=null){
        if(friendRows!=null||(section=="Removed")!=permanent||Trading)return false;
        var cards=requested.Distinct().OrderBy(c=>c.Display).ThenBy(c=>c.Printing).ToList();
        if(cards.Count==0||cards.Any(c=>c.Removed!=permanent))return false;
        int copies=cards.Sum(c=>c.Quantity);
        string total=copies+(copies==1?" copy":" copies")+" in "+cards.Count+(cards.Count==1?" entry":" entries");
        int hidden=cards.Except(matches).Count();
        var dialog=Popup("Binder Wisp  \u00b7  Confirm deletion",570,Math.Min(560,305+cards.Count*38));
        dialog.Owner=owner;dialog.MinWidth=490;dialog.MinHeight=340;dialog.ShowInTaskbar=false;
        var panel=new DockPanel{Margin=new Thickness(24,20,24,20)};
        dialog.Content=panel;
        var title=Txt((permanent?"Permanently delete ":"Move to Removed: ")+total+"?",21,"#FFB1BB",true);
        title.TextWrapping=TextWrapping.Wrap;
        Dock(panel,title,System.Windows.Controls.Dock.Top);
        var warning=Txt(permanent?"This cannot be undone. Binder Wisp will delete every copy listed below and any catalog images no other entry uses. Matching single-image originals in Scanned Cards will also be deleted when no other entry uses them.":"Every copy listed below will move to Removed. You can restore these entries there.",14);
        warning.TextWrapping=TextWrapping.Wrap;warning.Margin=new Thickness(0,10,0,12);
        Dock(panel,warning,System.Windows.Controls.Dock.Top);
        if(hidden>0){
            var note=Txt(hidden+(hidden==1?" selected entry is":" selected entries are")+" outside the current filter.",14,"#FFD18E",true);
            note.Margin=new Thickness(0,0,0,10);Dock(panel,note,System.Windows.Controls.Dock.Top);
        }
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};
        var cancel=new Btn{Name="CancelDelete",Content="Cancel",IsCancel=true,IsDefault=true,Margin=new Thickness(0,0,10,0)};
        var confirm=new Btn{Name="ConfirmDelete",Content=permanent?"Delete permanently":"Move to Removed",Background=Ink("#872F42"),Foreground=Ink("#FFFFFF"),BorderBrush=Ink("#B74D61")};
        footer.Children.Add(cancel);footer.Children.Add(confirm);
        Dock(panel,footer,System.Windows.Controls.Dock.Bottom);
        panel.Children.Add(new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalContentAlignment=VerticalAlignment.Top,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Text=string.Join("\n",cards.Select(c=>
                c.Quantity+" \u00d7 "+c.Display+"    "+c.Printing+"    "+(c.Finish==""?"":c.Finish+"    ")+Storage.Label(c.Location)))});
        dialog.Loaded+=delegate{cancel.Focus();};
        confirm.Click+=delegate{dialog.DialogResult=true;};
        if(inspect!=null)inspect(dialog);
        if(dialog.ShowDialog()!=true)return false;

        int skipped=0;
        try{if(permanent)skipped=cat.DeleteRemoved(cards);else cat.RemoveEntries(cards);}
        catch(Exception e){MessageBox.Show(owner,e.Message,"Could not delete cards",MessageBoxButton.OK,MessageBoxImage.Warning);return false;}
        int previous=page;
        selectedCards.Clear();selecting=false;cache.Clear();
        Refresh();page=previous;Draw();
        Status(permanent?"Permanently deleted "+total+".":"Moved "+total+" to Removed.");
        if(skipped>0)MessageBox.Show(owner,"The cards were deleted, but Binder Wisp could not remove "+skipped+
            (skipped==1?" unused catalog image.":" unused catalog images."),"Image cleanup",MessageBoxButton.OK,MessageBoxImage.Warning);
        return true;
    }
}
