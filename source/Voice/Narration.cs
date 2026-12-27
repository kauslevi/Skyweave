using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SkyVoice {
    internal enum NarrationMode { Full,Important,Final }
    internal static class Narration {
        // Plain replies are answers. The companion's two-part input and named
        // canvas are progress updates. Never suppress the separate idle warning.
        static readonly Regex Important=new Regex(
            @"\b(?:important|warning|attention|blocked|blocker|can(?:not|'t|’t)|could(?: not|n't|n’t)|unable|failed|failure|error|missing|unavailable|problem|issue|risk|need(?:s)? (?:you|your|permission|approval|access|confirmation)|please (?:confirm|choose|sign in|approve|check)|waiting for you|paused|stopped|approval|permission|completed?|done|finished|ready|resolved|fixed|succeeded|successful(?:ly)?|saved|verified|passed|cancelled|canceled|decision|required)\b",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal static bool Allow(NarrationMode mode,string line,bool progress){
            if(!Caption.Speakable(line))return false;
            if(!progress || mode==NarrationMode.Full)return true;
            return mode==NarrationMode.Important && (Important.IsMatch(line) || line.TrimEnd().EndsWith("?"));
        }
        internal static string Format(long seconds){
            seconds=Math.Max(0,seconds);
            return seconds>=3600 ? String.Format("{0}:{1:00}:{2:00}",seconds/3600,seconds/60%60,seconds%60)
                                 : String.Format("{0:00}:{1:00}",seconds/60,seconds%60);
        }
    }
    internal sealed class RecentSpeech {
        internal sealed class Entry {
            internal readonly string Line,At;
            public Entry(string line,string at){Line=line;At=at;}
        }
        const int Limit=8;
        readonly List<Entry> items=new List<Entry>();
        internal event Action Changed;
        internal int Count{get{return items.Count;}}
        internal Entry this[int i]{get{return items[i];}}
        internal string Last{get{return Count==0?null:items[0].Line;}}
        internal void Record(string line,string at){
            if(!Caption.Speakable(line) || line==Last)return;
            items.Insert(0,new Entry(line,at));
            if(items.Count>Limit)items.RemoveAt(Limit);
            if(Changed!=null)Changed();
        }
        internal void Clear(){
            items.Clear();
            if(Changed!=null)Changed();
        }
    }
}
