using System;
using System.Drawing;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace SkyVoice {
    // Portable refers to the application folder. User settings never travel with it.
    internal static class PortableSettings {
        const string SetupGate=@"Local\SkydiveVoicePortable_Setup_v1";
        internal const string Product="Skyweave 5.1.2 · Portable preview";
        internal static bool AllowKokoro {get;private set;}
        internal static void UseSavedKokoroChoice(Preferences prefs){AllowKokoro=prefs.AllowKokoro;}
        internal static bool AllowMicPause {get;private set;}
        // A location tag limits consent to this folder. It is not an integrity check.
        internal static string SpeechLocation {
            get{
                var dir=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\');
                using(var hash=SHA256.Create())
                    return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(dir)));
            }
        }

        static string ValidateDirectory(string path){
            if(String.IsNullOrWhiteSpace(path) || path.Length<3 || path[1]!=':' || path[2]!='\\')
                throw new IOException("Use an ordinary local Windows folder.");
            string full=Path.GetFullPath(path);
            var root=Path.GetPathRoot(full);
            var drive=new DriveInfo(root);
            if(drive.DriveType!=DriveType.Fixed && drive.DriveType!=DriveType.Removable)
                throw new IOException("Use local storage for the application and its data.");
            string at=root;
            foreach(string part in full.Substring(root.Length).Split('\\')){
                if(part.Length==0)continue;
                at=Path.Combine(at,part);
                if(File.Exists(at))throw new IOException("A file occupies a required portable data directory.");
                if(!Directory.Exists(at))continue;
                if((File.GetAttributes(at)&(FileAttributes.ReparsePoint|FileAttributes.Offline|(FileAttributes)0x00040000|(FileAttributes)0x00400000))!=0)
                    throw new IOException("Use local folders without links or offline placeholders.");
            }
            return full;
        }
        internal static string Home {
            get{
                string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify);
                if(String.IsNullOrWhiteSpace(local))throw new IOException("Windows local application data is unavailable.");
                return ValidateDirectory(Path.Combine(local,"SkydiveVoicePortable","v1"));
            }
        }
        internal static string OptionsPath {get{return Path.Combine(Home,"options.ini");}}
        internal static void EnsureHome(){
            var folder=Home;
            Directory.CreateDirectory(folder);
            ValidateDirectory(folder);
        }
        static bool MarkerPresent(string name){
            // Only check for an existing singleton. Never create, acquire or signal it.
            try{
                using(var other=Mutex.OpenExisting(name,MutexRights.Synchronize))return true;
            }catch(WaitHandleCannotBeOpenedException){return false;}
            catch(Exception){return true;}
        }
        internal static bool LegacyVoicePresent(){return MarkerPresent(@"Local\SkydiveVoice_1935A8B7");}
        internal static bool IsConfigured(){
            try{
                ValidateDirectory(AppDomain.CurrentDomain.BaseDirectory);
                return !MarkerPresent(SetupGate) && new Preferences(OptionsPath).Configured && !MarkerPresent(SetupGate);
            }catch(Exception){return false;}
        }
        internal static Preferences Open(bool linked,bool configure){
            ValidateDirectory(AppDomain.CurrentDomain.BaseDirectory);
            var settings=new Preferences(OptionsPath);
            // The shortcut must never accept the setup choices for someone else.
            if(!settings.Configured || configure){
                if(linked)return null;
                // A previous settings file must not authorize a shortcut launch
                // while its owner has the reconfiguration dialog open.
                using(var gate=new Mutex(false,SetupGate))
                using(var window=new PortableSetup(settings)){
                    if(window.ShowDialog()!=DialogResult.OK)return null;
                }
            }
            AllowMicPause=settings.AllowMicPause;
            AllowKokoro=settings.AllowKokoro;
            return settings;
        }
    }

    internal sealed class PortableSetup:Form {
        readonly Preferences target;
        readonly ChatCombo voice=new ChatCombo();
        readonly CheckBox speech,local,mic,duck,idle;
        readonly NumericUpDown level=new NumericUpDown();
        readonly Panel body=new Panel();
        readonly string[] windows;
        readonly float zoom;
        int S(int value){return (int)Math.Round(zoom*value);}
        Rectangle Box(int x,int y,int w,int h){return new Rectangle(S(x),S(y),S(w),S(h));}
        Font Face(int size,bool bold){
            return new Font(bold?"Segoe UI Semibold":"Segoe UI",size*zoom,FontStyle.Regular,GraphicsUnit.Pixel);
        }
        void LabelAt(string text,int y,int h,int size=13,bool bold=false){
            var label=new Label{AutoSize=false,Bounds=Box(24,y,498,h),Text=text,UseMnemonic=false,
                Font=Face(size,bold),ForeColor=bold?ChatStyle.White:ChatStyle.Muted,TextAlign=ContentAlignment.MiddleLeft};
            body.Controls.Add(label);
        }
        CheckBox Toggle(string text,int y,bool value){
            var option=new ChatSwitch{Text=text,AccessibleName=text,Bounds=Box(24,y,491,29),AutoSize=false,
                Checked=value,UseMnemonic=false,ForeColor=ChatStyle.White,BackColor=ChatStyle.Base};
            body.Controls.Add(option);
            return option;
        }
        static string[] WindowsVoices(){
            try{
                using(var synth=new SpeechSynthesizer()){
                    return Speaker.WindowsNames(synth);
                }
            }catch(Exception){return new string[0];}
        }
        // A missing voice may return on the next launch. Never persist a display
        // label as a voice name or silently replace a saved choice during setup.
        string retainedVoice;
        bool KeepingVoice {get{return retainedVoice!=null && voice.SelectedIndex==0;}}
        string SelectedVoice {get{return KeepingVoice?retainedVoice:(voice.SelectedItem as string??"");}}
        void UpdateSpeechChoice(){
            speech.Enabled=voice.Enabled && (!KeepingVoice || windows.Length>0);
            if(!speech.Enabled)speech.Checked=false;
        }
        void RefreshVoices(string preferred){
            voice.Items.Clear();
            foreach(string name in windows)voice.Items.Add(name);
            if(local.Checked)foreach(string name in LocalVoice.SetupChoices())voice.Items.Add(name);
            voice.Enabled=voice.Items.Count!=0;
            int i=voice.Items.IndexOf(preferred??"");
            retainedVoice=null;
            if(!voice.Enabled){
                retainedVoice=target.Voice;
                voice.Items.Add("No speech voice available");
            }else if(i<0 && target.Configured && String.IsNullOrEmpty(preferred) && String.IsNullOrEmpty(target.Voice)){
                // An empty preference follows the Windows default. Reopening
                // settings must not pin the first name in the sorted list.
                retainedVoice="";
                voice.Items.Insert(0,windows.Length>0?"Windows default":"Captions only");
            }else if(i<0 && !String.IsNullOrEmpty(preferred) && preferred==target.Voice){
                retainedVoice=preferred;
                voice.Items.Insert(0,windows.Length>0?"Keep saved · Windows fallback":"Keep saved · Captions only");
            }
            voice.SelectedIndex=i>=0?i:0;
            UpdateSpeechChoice();
        }
        internal PortableSetup(Preferences prefs){
            target=prefs;
            Text=PortableSettings.Product;
            FormBorderStyle=FormBorderStyle.FixedDialog;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.CenterScreen;MaximizeBox=MinimizeBox=false;
            BackColor=ChatStyle.Base;ForeColor=ChatStyle.White;
            using(var g=CreateGraphics())zoom=Math.Max(1f,g.DpiX/96f);
            Font=Face(13,false);
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize=new Size(Math.Min(S(558),Math.Max(240,area.Width-S(38))),
                Math.Min(S(620),Math.Max(220,area.Height-S(90))));
            var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true,BackColor=BackColor};
            Controls.Add(scroll);
            body.Size=new Size(S(540),S(617));body.BackColor=BackColor;scroll.Controls.Add(body);
            LabelAt("Set up Skyweave",12,37,22,true);
            LabelAt("This independent companion runs locally. It can display replies without speech. It never launches Skydive during setup.",51,46);
            speech=Toggle("Speak replies aloud",103,prefs.Enabled);
            voice.AccessibleName="Speech voice";voice.Font=Font;voice.Bounds=Box(24,142,296,30);body.Controls.Add(voice);
            body.Controls.Add(new Label{Text="Volume %",TextAlign=ContentAlignment.MiddleCenter,
                Bounds=Box(328,141,93,30),ForeColor=ChatStyle.Muted});
            level.AccessibleName="Voice volume in percent";level.Minimum=0;level.Maximum=100;
            level.BackColor=ChatStyle.Well;level.ForeColor=ChatStyle.White;level.Value=prefs.Volume;
            level.Bounds=Box(425,144,89,28);body.Controls.Add(level);
            bool files=LocalVoice.OfflineFilesPresent;
            local=Toggle("Use offline Kokoro voices",183,files && prefs.AllowKokoro);
            local.Visible=local.Enabled=files;
            string caption=target.Configured?"Install and select Kokoro  ·  405 MB":"Install Kokoro and turn on speech  ·  405 MB";
            var install=new ChatButton{Text=caption,AccessibleName=caption,
                BackColor=ChatStyle.Line,ForeColor=ChatStyle.White,Bounds=Box(24,183,491,31),
                Font=Face(13,true),Visible=!files};
            var help=new Label{AutoSize=false,Bounds=Box(24,215,498,50),UseMnemonic=false,
                Font=Face(13,false),ForeColor=ChatStyle.Muted,TextAlign=ContentAlignment.MiddleLeft};
            const string trusted="Enable only if you trust the speech files in LocalSpeech. Choose your preferred voice above.";
            help.Text=files?trusted:"Free download from Python.org, PyPI and GitHub. Runs a silent voice check. Speech stays local. No API key.";
            body.Controls.Add(install);body.Controls.Add(help);
            install.Click+=(sender,e)=>{
                if(!install.Enabled)return;
                install.Enabled=false;
                bool completed=false;
                try{completed=KokoroProgress.Install(this);}
                finally{install.Enabled=true;}
                if(!LocalVoice.OfflineFilesPresent)return;
                install.Visible=false;local.Enabled=local.Visible=true;
                if(!completed){local.Checked=false;RefreshVoices(target.Voice);help.Text=trusted;return;}
                string choice=LocalVoice.Knows(target.Voice)?target.Voice:"Heart (US)";
                local.Checked=true;
                RefreshVoices(choice);
                if(!target.Configured)speech.Checked=true;
                help.Text=speech.Checked?"Kokoro is ready. Pick a voice, then save choices. See microphone options below for use while listening.":"Kokoro is installed. Turn on Speak replies aloud for narration. Save choices to apply.";
            };
            windows=WindowsVoices();
            RefreshVoices(target.Voice);
            voice.SelectionChangeCommitted+=(sender,e)=>UpdateSpeechChoice();
            local.CheckedChanged+=(sender,e)=>RefreshVoices(SelectedVoice);
            mic=Toggle("Temporarily mute the active Skydive mic during speech",269,prefs.AllowMicPause);
            LabelAt("Muting can affect other apps using that microphone. Leave this off to keep replies silent while Skydive has an open, unmuted microphone.",301,48);
            duck=Toggle("Lower other apps to 10% of their volume during speech",356,prefs.Ducking);
            idle=Toggle("Request a normal close after 10 minutes of verified idle",392,prefs.AutoQuit);
            LabelAt("Idle checking uses activity timestamps, Skydive controls and mic levels. It warns at five minutes. A close request can be declined.",425,45);
            LabelAt("Tools detects the foreground app and display. Summaries and keyboard takeover start off. See Privacy & safety. Local data is shared across Skydive accounts using this Windows login.",475,71);
            var cancel=new ChatButton{Text="Cancel",DialogResult=DialogResult.Cancel,BackColor=ChatStyle.Line,
                ForeColor=ChatStyle.White,Bounds=Box(271,558,107,37)};
            var save=new ChatButton{Text="Save choices",BackColor=ChatStyle.White,ForeColor=ChatStyle.Base,
                Bounds=Box(386,558,130,37),Font=Face(13,true)};
            body.Controls.Add(cancel);body.Controls.Add(save);CancelButton=cancel;
            save.Click+=(sender,e)=>{
                target.Enabled=speech.Enabled && speech.Checked;
                target.AllowKokoro=local.Checked;target.AllowMicPause=mic.Checked;
                target.Voice=SelectedVoice;
                target.Volume=(int)level.Value;target.Ducking=duck.Checked;target.AutoQuit=idle.Checked;
                if(!target.Save()){
                    MessageBox.Show(this,"Unable to save the portable settings. Check that your Windows local application data folder is writable.",
                        Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    return;
                }
                DialogResult=DialogResult.OK;
            };
        }
    }
}
