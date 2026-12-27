using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SkyVoice {
    // Called only after an explicit install action. Voice and audio preferences belong to the caller.
    internal sealed class KokoroProgress : Form {
        readonly CancellationTokenSource cancellation;
        readonly Label heading,percent,stage;
        readonly Panel meter;
        readonly ChatButton action;
        readonly float zoom;
        int value;
        bool busy=true;

        internal static bool Install(IWin32Window owner){
            using(var source=new CancellationTokenSource())
            using(var dialog=new KokoroProgress(source)){
                dialog.StartPosition=owner==null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent;
                var result=owner==null?dialog.ShowDialog():dialog.ShowDialog(owner);
                return result==DialogResult.OK;
            }
        }

        int S(int n){return (int)Math.Round(n*zoom);}
        Rectangle Box(int x,int y,int w,int h){return new Rectangle(S(x),S(y),S(w),S(h));}

        KokoroProgress(CancellationTokenSource source){
            cancellation=source;
            Text="Skyweave · Kokoro";
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=false;
            ShowIcon=false;
            AutoScaleMode=AutoScaleMode.None;
            BackColor=ChatStyle.Base;
            ForeColor=ChatStyle.White;
            using(var g=CreateGraphics())zoom=Math.Max(1f,g.DpiX/96f);
            Font=new Font("Segoe UI",14*zoom,FontStyle.Regular,GraphicsUnit.Pixel);
            ClientSize=new Size(S(470),S(239));

            heading=new Label{Text="Installing Kokoro",Bounds=Box(22,14,350,38),
                Font=new Font("Segoe UI Semibold",20*zoom,FontStyle.Regular,GraphicsUnit.Pixel),
                TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
            percent=new Label{Text="0%",Bounds=Box(372,14,74,38),
                TextAlign=ContentAlignment.MiddleRight,ForeColor=ChatStyle.Tint};
            meter=new Panel{Bounds=Box(24,64,422,8),AccessibleRole=AccessibleRole.ProgressBar,
                AccessibleName="Kokoro installation progress",AccessibleDescription="0%"};
            meter.Paint+=PaintMeter;
            var messages=new Panel{Bounds=Box(22,90,426,82),AutoScroll=true};
            stage=new Label{AutoSize=true,MaximumSize=new Size(S(400),0),UseMnemonic=false,
                Text="Preparing the local voice files…",ForeColor=ChatStyle.Muted};
            messages.Controls.Add(stage);
            action=new ChatButton{Text="Cancel",AccessibleName="Cancel installation",Bounds=Box(328,182,118,36),
                BackColor=ChatStyle.Line,ForeColor=ChatStyle.White};
            action.Click+=(sender,e)=>StopOrClose();
            Controls.AddRange(new Control[]{heading,percent,meter,messages,action});
            Shown+=InstallOnShown;
        }

        void PaintMeter(object sender,PaintEventArgs e){
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var area=meter.ClientRectangle;
            using(var path=ChatStyle.Round(area,area.Height/2))
            using(var bg=new SolidBrush(ChatStyle.Line))
            using(var fg=new SolidBrush(ChatStyle.Tint)){
                g.FillPath(bg,path);
                int pixels=(int)Math.Round(area.Width*value/100.0);
                if(pixels>0){
                    g.SetClip(new Rectangle(0,0,pixels,area.Height),CombineMode.Intersect);
                    g.FillPath(fg,path);
                }
            }
        }

        void UpdateProgress(Tuple<int,string> update){
            if(!busy || IsDisposed || Disposing || cancellation.IsCancellationRequested || update==null)return;
            value=Math.Max(0,Math.Min(100,update.Item1));
            meter.AccessibleDescription=percent.Text=value+"%";
            meter.Invalidate();
            if(!String.IsNullOrWhiteSpace(update.Item2))stage.Text=update.Item2;
        }

        async void InstallOnShown(object sender,EventArgs e){
            Shown-=InstallOnShown;
            var token=cancellation.Token;
            IProgress<Tuple<int,string>> progress=new Progress<Tuple<int,string>>(UpdateProgress);
            string error=null;
            bool cancelled=token.IsCancellationRequested;
            if(!cancelled){
                try{
                    await Task.Run(()=>KokoroInstaller.Install(LocalVoice.Dir,token,progress));
                }catch(OperationCanceledException){cancelled=true;}
                catch(InvalidOperationException ex){error=ex.Message;}
                catch(Exception){error="The installer stopped unexpectedly. Check your connection and available disk space, then try again.";}
            }
            busy=false;
            if(cancelled){DialogResult=DialogResult.Cancel;return;}
            if(error==null && !token.IsCancellationRequested){DialogResult=DialogResult.OK;return;}

            // Cancellation can arrive after the final rename. Do not automatically activate the voice.
            heading.Text=error==null?"Kokoro files installed":"Installation failed";
            stage.Text=error==null?"Installation finished before it could be cancelled. Your voice choice is unchanged.":
                String.IsNullOrWhiteSpace(error)?"Kokoro could not be installed. Your voice choice is unchanged.":error;
            meter.Visible=percent.Visible=false;
            action.Text=action.AccessibleName="Close";
            action.Enabled=true;
            AcceptButton=action;
        }

        void StopOrClose(){
            if(!busy){DialogResult=DialogResult.Cancel;return;}
            if(cancellation.IsCancellationRequested)return;
            action.Enabled=false;
            heading.Text="Cancelling installation";
            stage.Text="Waiting for the installer to stop safely…";
            try{cancellation.Cancel();}
            catch(AggregateException){/* Keep the dialog open until the worker has returned. */}
        }

        protected override bool ProcessDialogKey(Keys keyData){
            if(keyData==Keys.Escape){StopOrClose();return true;}
            return base.ProcessDialogKey(keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e){
            if(busy){
                e.Cancel=true;
                DialogResult=DialogResult.None;
                StopOrClose();
            }
            base.OnFormClosing(e);
        }
    }
}
