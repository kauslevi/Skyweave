using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SkyVoice {
    // Presentation of one message only. Never sent to narration or storage.
    internal sealed class StatusNote {
        internal readonly string Heading,Lead,Detail,PreviewLead,PreviewDetail;
        internal readonly bool Attention;
        internal bool CanExpand {get{return Lead!=PreviewLead || Detail!=PreviewDetail;}}

        StatusNote(string heading,string lead,string detail,bool attention,bool progress){
            Heading=heading;Lead=lead;Detail=detail;Attention=attention;
            PreviewLead=progress?Shorten(lead,88):lead;
            PreviewDetail=progress?Shorten(detail,64):detail;
        }
        static string Shorten(string text,int limit){
            if(text.Length<=limit)return text;
            int[] starts=StringInfo.ParseCombiningCharacters(text);
            if(starts.Length<=limit)return text;
            int cut=starts[limit];
            int word=text.LastIndexOf(' ',cut-1);
            if(word>=cut*2/3)cut=word;
            return text.Substring(0,cut).TrimEnd()+"…";
        }
        const RegexOptions Rules=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        static readonly Regex Request=new Regex(
            @"^(?:please\s+)?(?:choose|select|confirm|approve|provide|tell me|let me know|decide)\b",Rules);
        static readonly Regex Issue=new Regex(
            @"^(?:blocked|error|failed|unable to|could not|cannot|can't|can’t|i (?:cannot|can't|can’t|could not))\b",Rules);
        static readonly Regex Purpose=new Regex(@"^(?:to|so(?!\s+far\b)|because|in order to)\s+",Rules);

        internal static StatusNote FromReply(string text){
            return FromDirect(Caption.ParseDirect(text));
        }
        internal static StatusNote FromDirect(Caption.DirectReply reply){
            return reply.HasPair?Progress(reply.Action,reply.Reason):
                new StatusNote("Answer",reply.Action,"",false,false);
        }
        internal static StatusNote Progress(string action,string reason){
            string first=action.Trim(),second=reason.Trim();
            if(String.Equals(first.TrimEnd('.'),second.TrimEnd('.'),StringComparison.OrdinalIgnoreCase) ||
               String.Equals(second,"N/A",StringComparison.OrdinalIgnoreCase))second="";

            // Put explicit questions and requests before their context. No invented
            // next steps, percentages, completion claims or approval actions.
            if(first.EndsWith("?"))return new StatusNote("Question",first,second,true,true);
            if(second.EndsWith("?"))return new StatusNote("Question",second,first,true,true);
            if(Request.IsMatch(first))return new StatusNote("Your input",first,second,true,true);
            if(Request.IsMatch(second))return new StatusNote("Your input",second,first,true,true);
            if(Issue.IsMatch(first))return new StatusNote("Issue",first,second,true,true);
            if(Issue.IsMatch(second))return new StatusNote("Issue",second,first,true,true);

            // Short purpose clauses read naturally as part of the same thought.
            if(Purpose.IsMatch(second) && first.Length+second.Length+1<=88 &&
               !first.EndsWith("!") && !first.EndsWith("…")){
                first=first.TrimEnd('.',',')+" "+Char.ToLowerInvariant(second[0])+second.Substring(1);
                second="";
            }
            return new StatusNote("Progress",first,second,false,true);
        }
    }
}
