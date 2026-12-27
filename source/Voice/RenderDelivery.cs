using System;
using System.IO;

namespace SkyVoice {
    // The renderer completion path is separate so its collaborators can be
    // replaced by inert test doubles without compiling the desktop application.
    sealed partial class Speaker {
        void Backup(){
            request=null;pump.Stop();Release();Fallback=true;
            WindowsSpeak(current);
        }
        void FinishRender(byte[] bytes){
            request=null;
            // A rejected packet must never acquire protection for local output.
            // Windows fallback performs its own safety checks for the original text.
            if(!RendererWave.IsFrame(bytes)){Backup();return;}
            Fallback=false;
            if(testOutput!=null){
                byte[] scaled;
                try{scaled=VoiceGain.Adjust(bytes,volume);}
                catch(InvalidDataException){Backup();return;}
                try{testOutput.Write(scaled,0,scaled.Length);}
                catch(Exception){Failed=true;Cancel();return;}
                pump.Stop();Next();return;
            }
            if(!ProtectAudio())return;
            try{output=new VoiceOutput(bytes,volume);}
            catch(Exception){EndProtection();Backup();return;}
            PlaybackStarted();
        }
    }
}
