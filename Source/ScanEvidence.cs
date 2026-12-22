using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed class ScanEvidence {
    readonly HashSet<string> phrases;
    internal static string CleanTitle(string title){
        return Regex.Replace(title??"", @"(?<=\p{L})\s*\(\s*t\s*\)\s*(?=\p{L})",", ",RegexOptions.IgnoreCase);
    }
    static IEnumerable<string> Phrases(string text){
        var words=Regex.Matches((text??"").ToLowerInvariant(),@"[\p{L}\d]+").Cast<Match>().Select(m=>m.Value).ToArray();
        for(int i=0;i+3<words.Length;i++)yield return string.Join(" ",words,i,4);
    }
    internal ScanEvidence(Card scan){phrases=new HashSet<string>(Phrases(scan.Text));}
    internal static bool OneTitleError(string left,string right){
        string a=Catalog.Fold(CleanTitle(left)),b=Catalog.Fold(right);
        if(a.Length<6||Math.Abs(a.Length-b.Length)>1)return false;
        int i=0,j=0,errors=0;
        while(i<a.Length&&j<b.Length){
            if(a[i]==b[j]){i++;j++;continue;}
            if(++errors>1)return false;
            if(a.Length>=b.Length)i++;
            if(b.Length>=a.Length)j++;
        }
        return errors+(a.Length-i)+(b.Length-j)<=1;
    }
    internal int Score(ScryfallCard printing){
        if(phrases.Count==0)return 0;
        return Phrases(printing.oracle_text).Distinct().Count(phrases.Contains);
    }
}
