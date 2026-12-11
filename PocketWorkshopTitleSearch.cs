using System.Text;
using System.Text.RegularExpressions;
namespace RotatingArtLauncher.Workshop;

// Port of ui/launcher/src/domain/title-search.ts, preserving server order on ties.
internal static class PocketWorkshopTitleSearch
{
    private static string SearchText(string text)=>Regex.Replace(text.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Trim(),@"\s+"," ");
    private static string Compact(string text)=>Regex.Replace(text,@"[\p{P}\p{Z}\s]+","");
    private static HashSet<string> Pairs(string text) {
        var chars=text.EnumerateRunes().Select(r=>r.ToString()).ToArray();var pairs=new HashSet<string>();
        for(int i=1;i<chars.Length;i++)pairs.Add(chars[i-1]+chars[i]);return pairs;
    }
    internal static IEnumerable<T> Rank<T>(IEnumerable<T> items,string query,Func<T,string> titleOf) {
        string term=SearchText(query);if(term.Length==0)return items;
        string key=Compact(term);var pairs=Pairs(key);var words=term.Split(' ');
        return items.Select((item,index)=>{
            string title=SearchText(titleOf(item)),name=Compact(title);int group=6;double score=0;
            if(title==term)group=0;
            else if(key.Length>0&&name==key)group=1;
            else if(key.Length>0&&name.StartsWith(key,StringComparison.Ordinal))group=2;
            else if(key.Length>0&&name.Contains(key,StringComparison.Ordinal))group=3;
            else if(words.Length>1&&words.All(word=>title.Contains(word,StringComparison.Ordinal)))group=4;
            else if(key.Length>=3){var candidates=Pairs(name);score=2.0*pairs.Count(candidates.Contains)/Math.Max(1,pairs.Count+candidates.Count);if(score>=.4)group=5;}
            if(group>=2&&group<=4)score=(double)key.Length/Math.Max(1,name.Length);
            return(item,index,group,score);
        }).OrderBy(v=>v.group).ThenByDescending(v=>v.score).ThenBy(v=>v.index).Select(v=>v.item);
    }
}
