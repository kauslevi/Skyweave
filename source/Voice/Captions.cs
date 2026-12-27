using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace SkyVoice {
    static class Caption {
        // Keep syntax on screen only. Block a whole utterance when reading part could
        // disclose a private location, token, address or fragment of source code.
        static readonly Regex Syntax=new Regex(
            @"(?:`|~~~|[a-z][a-z0-9+.-]*://|\bwww\.|\b[a-z0-9-]+(?:\.[a-z0-9-]+)*\.(?:com|net|io|org|dev|edu|gov|app|co|ai|us|uk|me|info|xyz|site|cloud)\b|\b[a-z]:[\\/]|\\\\|(?:^|[\s('""=])(?:~|\.{1,2})?[\\/][^\s,;]|\w[\\/]\w+[/\\]|[{}]|=>|\$\(|</?[A-Za-z][^>]*>|\b(?:def|function|class|const|var)\s+\w+\s*[=(:]|\w+\([^)]*\)\s*;)",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        public static bool Speakable(string value){
            return !String.IsNullOrWhiteSpace(value) && value.Length<=380 && !NeverSpeak.IsMatch(value) && !Syntax.IsMatch(value);
        }
        static readonly Regex Spaces = new Regex(@"\s+");
        static readonly Regex Pair = new Regex(
            @"(?:^|[\s|])NOW\b[\s:|.\u2013\u2014-]+(.{1,185}?)\s*[\s|;•]+\bWHY\b[\s:|.\u2013\u2014-]+(.{1,185})$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex NeverSpeak = new Regex(
            @"(?:https?://|www\.|[^\s@]+@[^\s@]+\.[a-z]+|\b\d{5,}\b|[a-zA-Z0-9_-]{32,}|\b(?:password|passcode|secret key|api key|pin code|verification code|access token)\s*(?:is|=|:))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static string Read(string text) {
            string action,reason;
            return Read(text,out action,out reason);
        }
        internal static string Read(string text,out string action,out string reason) {
            action=reason=null;
            if (String.IsNullOrWhiteSpace(text) || text.Length > 1024) return null;
            string s = Spaces.Replace(text, " ").Trim();
            s = Regex.Replace(s, @"\s+[-–—|]\s+(?:OpenAI )?Skydive(?: Canvas)?$", "", RegexOptions.IgnoreCase);
            var match = Pair.Match(s);
            if (!match.Success) return null;
            string now = Part(match.Groups[1].Value);
            string why = Part(match.Groups[2].Value);
            if (now.Length < 2 || why.Length < 2 || !Speakable(now+" "+why)) return null;
            if (Regex.IsMatch(why, @"\bNOW\s*[:|–—-]", RegexOptions.IgnoreCase)) return null;
            // Only the already-filtered pair can reach the status card.
            action=now;reason=why;
            if(Regex.IsMatch(why,@"^(to |so |because |in order to )",RegexOptions.IgnoreCase))
                return now.TrimEnd('.','!',',') + " " + Sentence(Char.ToLowerInvariant(why[0])+why.Substring(1));
            return Sentence(now)+" "+Sentence(why);
        }
        // Preserve the original split for checkpoint text and narration mode only.
        internal static void Parts(string text,out string action,out string reason){
            string t=Spaces.Replace(text," ").Trim();
            if(t.IndexOf('|')>0){
                var items=t.Split(new[]{'|'},2);
                string left=Regex.Replace(items[0],@"^NOW\b[\s:.\u2013\u2014-]*","",RegexOptions.IgnoreCase).Trim();
                string right=Regex.Replace(items[1].Trim(),@"^WHY\b[\s:.\u2013\u2014-]*","",RegexOptions.IgnoreCase).Trim();
                if(left.Length>0 && right.Length>0){action=left;reason=right;return;}
            }
            action=t;reason=null;
        }
        // Direct replies are parsed once. Keep the original for the existing
        // speech filter and observer. Card layout must never reorder narration.
        internal sealed class DirectReply {
            internal readonly string Original,Action,Reason;
            internal bool HasPair {get{return Reason!=null;}}
            // The old channel classification controls Final mode and checkpoints,
            // even when a legacy no-bar label pair improves the card layout.
            internal bool ProgressForMode {
                get{string a,b;Parts(Original,out a,out b);return b!=null;}
            }
            internal DirectReply(string original,string action,string reason){
                Original=original;Action=action;Reason=reason;
            }
            internal string Speech {
                get{
                    if(!Speakable(Original) || Original.Length>360 || Action.Length==0)return null;
                    if(!HasPair)return Action;
                    // Keep a repeated separator on the card, but do not narrate it.
                    string tail=Reason.TrimStart('|',' ');
                    if(tail.Length==0)return SpokenSentence(Action);
                    // Do not turn prose back into a synthetic NOW/WHY title.
                    if(!Action.EndsWith("?") && !Action.EndsWith("!") && !Action.EndsWith("…") &&
                       Regex.IsMatch(tail,@"^(to |so |because |in order to )",RegexOptions.IgnoreCase))
                        return Action.TrimEnd('.',',')+" "+SpokenSentence(Char.ToLowerInvariant(tail[0])+tail.Substring(1));
                    return SpokenSentence(Action)+" "+SpokenSentence(tail);
                }
            }
            static string SpokenSentence(string s){return s.EndsWith("…")?s:Sentence(s);}
        }

        // Bare words count only in a complete, uppercase legacy pair. A colon
        // or a separated dash is explicit in either case. Keep "Now-playing",
        // "Now..." and "Why?" intact. Uppercase dash and period labels remain valid.
        const string Mark=@"(?:\s*:|\s+[-–—]|[-–—](?=\s))\s*";
        // Bare uppercase or decorated legacy labels need a complete pair.
        // Keep ordinary words, hyphenated names and isolated bracketed text intact.
        const string LeftLabel=@"(?:(?i:NOW)"+Mark+@"|NOW(?:[-–—]|\.(?!\.))\s*|"+
            @"(?<pairOnly>NOW\s+|(?i:\*\*NOW:\*\*|\*\*NOW\*\*:|\[NOW\]:?)\s*))";
        const string RightLabel=@"(?:(?i:WHY)"+Mark+@"|WHY(?:[-–—]|\.(?!\.))\s*|"+
            @"(?<pairOnly>WHY\s+|(?i:\*\*WHY:\*\*|\*\*WHY\*\*:|\[WHY\]:?)\s*))";
        // Optional direct-entry headings only. Native titles still require the
        // separately validated legacy format. Neither heading is spoken.
        static readonly Regex ProgressStart=new Regex(@"^Progress\s*:\s*",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex DetailStart=new Regex(@"^(?:Details|Purpose)\s*:\s*",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex LeftStart=new Regex("^"+LeftLabel,RegexOptions.CultureInvariant);
        static readonly Regex RightStart=new Regex("^"+RightLabel,RegexOptions.CultureInvariant);
        static readonly Regex LegacyBreak=new Regex(@"(?:\s*[;•]\s*|\s+)"+RightLabel,RegexOptions.CultureInvariant);

        internal static DirectReply ParseDirect(string text){
            text=text??"";
            string clean=Spaces.Replace(text," ").Trim();
            int bar=clean.IndexOf('|');
            var plain=new DirectReply(text,clean,null);
            if(bar==0)return plain;
            // A vertical bar can itself be the label punctuation in an old
            // three-bar title. Only accept this exact form through title validation.
            if(bar>0 && String.Equals(clean.Substring(0,bar).Trim(),"NOW",StringComparison.OrdinalIgnoreCase)){
                var fields=clean.Split(new[]{'|'},4);
                if(fields.Length==4 && String.Equals(fields[2].Trim(),"WHY",StringComparison.OrdinalIgnoreCase)){
                    // Read validates the title. Use the actual bars for field
                    // boundaries so an ordinary "why" inside the action survives.
                    string firstField=fields[1].Trim(),secondField=fields[3].Trim();
                    if(firstField.Length==0 || secondField.Length==0 || Read(clean)==null)return plain;
                    return new DirectReply(text,firstField,WithoutTitleSuffix(secondField));
                }
            }
            string core=WithoutTitleSuffix(clean);
            if(bar<0 || (core.Length<clean.Length && core.IndexOf('|')<0 &&
                         LeftStart.IsMatch(core) && LegacyBreak.IsMatch(core))){
                // Legacy titles also use a semicolon, bullet or space between fields.
                var prefix=LeftStart.Match(core);
                if(!prefix.Success)return plain;
                var split=LegacyBreak.Match(core,prefix.Length);
                if(!split.Success)return plain;
                string first=core.Substring(prefix.Length,split.Index-prefix.Length).Trim();
                string last=core.Substring(split.Index+split.Length).Trim();
                if(first.Length==0 || last.Length==0)return plain;
                return new DirectReply(text,first,last);
            }
            string left=clean.Substring(0,bar).Trim();
            string right=clean.Substring(bar+1).Trim();
            // For ordinary input only the first bar separates the fields.
            // Repeated bars before an explicit legacy WHY marker are delimiters.
            string labelledRight=right.TrimStart('|',' ');
            var progress=ProgressStart.Match(left);
            if(progress.Success){
                var detail=DetailStart.Match(labelledRight);
                if(detail.Success){
                    string message=left.Substring(progress.Length).Trim();
                    string context=labelledRight.Substring(detail.Length).Trim();
                    if(message.Length==0 || context.Length==0)return plain;
                    return new DirectReply(text,message,context);
                }
            }
            var a=LeftStart.Match(left);
            var b=RightStart.Match(labelledRight);
            bool paired=a.Success && b.Success;
            if(a.Success && (paired || !a.Groups["pairOnly"].Success))
                left=left.Substring(a.Length).Trim();
            if(b.Success && (paired || !b.Groups["pairOnly"].Success))
                right=labelledRight.Substring(b.Length).Trim();
            if(left.Length==0 || right.Length==0)return plain;
            return new DirectReply(text,left,paired?WithoutTitleSuffix(right):right);
        }
        static string WithoutTitleSuffix(string text){
            return Regex.Replace(text,@"\s+[-–—|]\s+(?:OpenAI )?Skydive(?: Canvas)?$","",RegexOptions.IgnoreCase);
        }
        internal static string Direct(string text){return ParseDirect(text).Speech;}
        static string Part(string s) {return s.Trim(' ', '|','*','•','-','–','—',';',':');}
        static string Sentence(string s) {return ".!?".Contains(s.Last()) ? s : s+".";}
    }

    static class NativeTitle {
        delegate bool Visit(IntPtr hwnd,IntPtr unused);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visit visit, IntPtr data);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder result,int max);
        // Window titles are read only for Skydive. No screen capture, user input or hooks.
        internal static string Current(HashSet<int> appIds) {
            string action,reason;
            return Current(appIds,out action,out reason);
        }
        internal static string Current(HashSet<int> appIds,out string action,out string reason) {
            action=reason=null;
            if(appIds.Count==0)return null;
            string phrase=null,first=null,second=null;
            EnumWindows(delegate(IntPtr hwnd, IntPtr unused) {
                int pid; GetWindowThreadProcessId(hwnd,out pid);
                if(!appIds.Contains(pid) || !IsWindowVisible(hwnd))return true;
                var name=new StringBuilder(512);
                if(GetWindowText(hwnd,name,name.Capacity)>0) phrase=Caption.Read(name.ToString(),out first,out second);
                return phrase==null;
            },IntPtr.Zero);
            if(phrase!=null){action=first;reason=second;}
            return phrase;
        }
    }
}
