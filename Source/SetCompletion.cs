using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

internal partial class MainApp {
    bool completionPinned;
    string completionDetails;

    void InitCompletion(){
        var bar=Button("Completion");
        bar.MouseEnter+=delegate{ShowCompletionDetails(true);};
        bar.MouseLeave+=delegate{ShowCompletionDetails(false);};
        bar.Click+=delegate{
            if(completionDetails==null){
                failedSets.Remove(set);
                UpdateCompletion();
                ScheduleComparison();
                return;
            }
            completionPinned=!completionPinned;
            ShowCompletionDetails(bar.IsMouseOver);
        };
    }
    void ShowCompletionDetails(bool hovering){
        if(completionDetails!=null)
            Label("CompletionCaption").Text=hovering||completionPinned?completionDetails:"Set completion";
    }
    void UpdateCompletion(){
        var bar=Button("Completion");
        bar.Visibility=Visible(set!="");
        if(set=="")return;
        var rows=cat.Book==null?null:cat.Book.Local(set);
        var checklist=rows==null?new HashSet<string>():new HashSet<string>(rows.Select(p=>p.Key));
        int total=checklist.Count;
        var percent=Label("CompletionPercent");
        var track=Find<Grid>("CompletionTrack");
        track.Visibility=Visible(total>0);
        if(total==0){
            completionDetails=null;
            percent.Text="";
            bool known=SetDirectory.Valid(set)&&(sets.Find(set)!=null||cat.Live.Any(c=>c.Set==set&&c.Verified));
            bar.IsEnabled=known;
            var message=!known?"Set total unavailable · Check the set code":
                failedSets.Contains(set)?"Set total unavailable · Click to retry":"Getting set total from Scryfall…";
            Label("CompletionCaption").Text=message;
            AutomationProperties.SetName(bar,message);
            bar.ToolTip=null;
            return;
        }
        // Count each verified printing once across all finishes, locations and quantities.
        checklist.ExceptWith(cat.Live.Where(c=>c.Set==set&&c.Verified).Select(c=>c.Reference.Key));
        int missing=checklist.Count,owned=total-missing;
        track.ColumnDefinitions[0].Width=new GridLength(owned,GridUnitType.Star);
        track.ColumnDefinitions[1].Width=new GridLength(missing,GridUnitType.Star);
        Find<Border>("CompletionFill").Visibility=Visible(owned>0);
        double value=100.0*owned/total;
        percent.Text=(missing>0&&value>=99.95?"<100":owned>0&&value<0.05?"<0.1":value.ToString("0.#"))+"%";
        completionDetails=owned+" of "+total+(total==1?" printing":" printings")+" collected   ·   "+missing+" missing";
        bar.IsEnabled=true;
        ShowCompletionDetails(bar.IsMouseOver);
        bar.ToolTip="Each verified collector number counts once. Click to pin or unpin the counts.";
        AutomationProperties.SetName(bar,"Set completion, "+percent.Text+", "+completionDetails);
    }
}
