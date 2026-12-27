using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace SkyVoice {
    internal enum IdleAction { None, Warning, Close }
    // All elapsed values are monotonic milliseconds. No keyboard or mouse hooks.
    internal sealed class IdleClock {
        internal const long Warn=300000, Quit=600000;
        long start,lastKnown,previous;
        bool warned,uncertain;
        public bool Warning {get{return warned;}}
        public int Remaining(long now){return (int)Math.Max(0,(Quit-(now-start)+999)/1000);}
        public void Reset(long now){start=lastKnown=previous=now;warned=uncertain=false;}
        public IdleAction Observe(long now,SkyActivity activity,bool input){
            if(input || now<previous || now-previous>12000 || activity==SkyActivity.Busy){
                Reset(now);return IdleAction.None;
            }
            // Short provider outages pause rather than consume the remaining
            // time. A longer one invalidates the entire idle interval.
            if(uncertain || activity==SkyActivity.Unknown)start+=now-previous;
            uncertain=activity==SkyActivity.Unknown;
            previous=now;
            if(activity!=SkyActivity.Idle){
                if(now-lastKnown>12000)Reset(now);
                return IdleAction.None;
            }
            lastKnown=now;
            if(now-start>=Warn && !warned){warned=true;return IdleAction.Warning;}
            if(warned && now-start>=Quit)return IdleAction.Close;
            return IdleAction.None;
        }
    }
    internal sealed class IdleWatch {
        [StructLayout(LayoutKind.Sequential)]struct LastInput {public uint size,stamp;}
        [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput value);
        internal static bool TryInput(out uint stamp){
            var data=new LastInput{size=8};bool ok=GetLastInputInfo(ref data);stamp=data.stamp;return ok;
        }
        sealed class Sample {
            internal SkyActivity State;
            internal string Reason;
            internal Sample(SkyActivity state,string reason){State=state;Reason=reason;}
        }
        readonly Stopwatch wall=Stopwatch.StartNew();
        readonly IdleClock policy=new IdleClock();
        int pid,jobPid,consecutive,waitingPid;
        long created,started,next,requested=-1,epoch,jobEpoch,lastCheck=-1;
        uint input;
        Task<Sample> work;
        string reason="Waiting for Skydive";
        public bool Failed,Paused;
        internal bool AllowVisualCheck=true;
        public int SecondsLeft {get{return policy.Warning?policy.Remaining(wall.ElapsedMilliseconds):-1;}}
        internal bool ConfirmedIdle {
            get{return pid>0 && consecutive>=2 && lastCheck>=0 && wall.ElapsedMilliseconds-lastCheck<2800 && !Paused;}
        }
        internal string Summary {
            get{
                if(Failed)return "Could not close Skydive";
                if(pid==0 || Paused)return "Paused · "+reason;
                if(!ConfirmedIdle)return consecutive==0?reason:"Checking idle state";
                int left=policy.Remaining(wall.ElapsedMilliseconds);
                return left==0?"Verifying idle state":String.Format("Auto-quit in {0:00}:{1:00}",left/60,left%60);
            }
        }
        public void Touch(){
            policy.Reset(wall.ElapsedMilliseconds);epoch++;requested=-1;Failed=false;Paused=false;
            lastCheck=-1;consecutive=0;reason="Recent activity";
        }
        public void Start(HashSet<int> apps){
            Touch();pid=waitingPid=0;next=0;
            if(apps==null || apps.Count!=1){
                Paused=true;
                reason=apps==null?"Checking Skydive":apps.Count==0?"Waiting for Skydive":"Multiple sessions";
                return;
            }
            waitingPid=apps.First();
            TryAttach();
        }
        void TryAttach(){
            if(!SkydiveProcess.TryIdentify(waitingPid,out created)){
                Paused=true;reason="Checking Skydive";next=wall.ElapsedMilliseconds+1000;return;
            }
            Touch();pid=waitingPid;waitingPid=0;
            next=0;reason="Checking idle state";
            TryInput(out input);
        }
        static Sample Read(int candidate,long identity,bool allowVisual){
            try{
                string detail;
                var ui=SkydiveState.Probe(candidate,out detail,null,allowVisual);
                if(ui!=SkyActivity.Idle)return new Sample(ui,detail);
                bool? talking=MicGuard.HearingVoice(new HashSet<int>{candidate});
                if(!SkydiveProcess.Matches(candidate,identity))return new Sample(SkyActivity.Unknown,"Session changed");
                if(!talking.HasValue)return new Sample(SkyActivity.Unknown,"Microphone status unknown");
                return talking.Value ? new Sample(SkyActivity.Busy,"Microphone active") : new Sample(SkyActivity.Idle,"");
            }catch(Exception){return new Sample(SkyActivity.Unknown,"Activity check failed");}
        }
        void Unsure(long now,string detail){
            policy.Observe(now,SkyActivity.Unknown,false);Paused=true;reason=detail;
            consecutive=0;lastCheck=-1;requested=-1;
        }
        public IdleAction Poll(bool protect,string protectedReason=null){
            if(waitingPid!=0 && wall.ElapsedMilliseconds>=next)TryAttach();
            if(pid==0)return IdleAction.None;
            long now=wall.ElapsedMilliseconds;uint stamp;
            if(!TryInput(out stamp)){
                Touch();Paused=true;reason="Input status unknown";return IdleAction.None;
            }
            if(stamp!=input || protect){
                input=stamp;Touch();reason=protect?(protectedReason??"Voice controls active"):"Recent input";
                return IdleAction.None;
            }
            IdleAction action=IdleAction.None;
            if(work!=null){
                if(!work.IsCompleted){
                    if(now-started>2500)Unsure(now,"Waiting for controls");
                    return IdleAction.None;
                }
                bool stale=jobPid!=pid || jobEpoch!=epoch || now-started>2500;
                var sample=work.Status==TaskStatus.RanToCompletion?work.Result:null;
                work=null;
                if(stale || sample==null){
                    if(now-started>2500 || sample==null)Unsure(now,"Retrying activity check");
                    next=now;
                }else if(sample.State==SkyActivity.Unknown){
                    Unsure(now,sample.Reason);
                }else{
                    reason=sample.Reason;Paused=false;
                    if(sample.State==SkyActivity.Busy){requested=-1;Failed=false;consecutive=0;}
                    else if(lastCheck<0 || now-lastCheck>2800){consecutive=1;requested=-1;}
                    else consecutive=Math.Min(consecutive+1,2);
                    lastCheck=now;
                    action=policy.Observe(now,sample.State,false);
                    if(action==IdleAction.Close){
                        // Require consecutive fresh confirmations, including one
                        // started after the deadline and another after the grace.
                        if(!ConfirmedIdle || policy.Remaining(started)>0 || now-started>1400 ||
                                (requested>=0 && started-requested<3000))action=IdleAction.None;
                        else if(requested<0){
                            if(SkydiveProcess.Close(pid,created,input))requested=now;
                            else{Touch();Failed=true;}
                        }else{
                            // A dialog or a pending save can veto a normal close. Never force it.
                            Touch();Failed=true;
                        }
                    }
                }
            }
            if(work==null && now>=next){
                started=now;jobEpoch=epoch;jobPid=pid;next=now+900;
                int candidate=pid;long identity=created;bool allowVisual=AllowVisualCheck;
                work=Task.Run<Sample>(()=>Read(candidate,identity,allowVisual));
            }
            return action;
        }
    }
}
