using System;
using System.IO;

namespace SkyVoice {
    // Internal renderer protocol only. PCM starts at 44, without extra chunks.
    internal static class RendererWave {
        internal const int HeaderBytes=44, SampleRate=24000, BlockAlign=2;
        internal const int ByteRate=SampleRate*BlockAlign;
        // render.py accepts strictly less than 45 seconds before adding silence.
        const int LeadSamples=1200, TailSamples=4320;
        internal const int MaxBytes=HeaderBytes+(SampleRate*45-1+LeadSamples+TailSamples)*BlockAlign;

        static bool Tag(byte[] b,int offset,string text){
            for(int i=0;i<4;i++)if(b[offset+i]!=text[i])return false;
            return true;
        }
        static bool Fits(int size,int minimumSamples){
            return size>=HeaderBytes+minimumSamples*BlockAlign && size<=MaxBytes &&
                   (size-HeaderBytes)%BlockAlign==0;
        }
        internal static bool IsValid(byte[] wave){
            if(wave==null || !Fits(wave.Length,1))return false;
            // The Windows x64 target and this wire format are little-endian.
            return Tag(wave,0,"RIFF") && BitConverter.ToInt32(wave,4)==wave.Length-8 &&
                   Tag(wave,8,"WAVE") && Tag(wave,12,"fmt ") &&
                   BitConverter.ToInt32(wave,16)==16 && BitConverter.ToInt16(wave,20)==1 &&
                   BitConverter.ToInt16(wave,22)==1 && BitConverter.ToInt32(wave,24)==SampleRate &&
                   BitConverter.ToInt32(wave,28)==ByteRate && BitConverter.ToInt16(wave,32)==BlockAlign &&
                   BitConverter.ToInt16(wave,34)==16 && Tag(wave,36,"data") &&
                   BitConverter.ToInt32(wave,40)==wave.Length-HeaderBytes;
        }
        // Preserve the pipe's two-sample minimum and the gain helper's one-sample minimum.
        internal static bool IsFrame(byte[] wave){
            return wave!=null && Fits(wave.Length,2) && IsValid(wave);
        }
        internal static byte[] ReadFrame(BinaryReader source){
            try{
                int length=source.ReadInt32();
                if(!Fits(length,2))return null; // Bound the allocation before reading any payload.
                byte[] bytes=source.ReadBytes(length);
                return bytes.Length==length && IsFrame(bytes)?bytes:null;
            }catch(IOException){return null;}
        }
    }

    internal static class VoiceGain {
        internal static int Clamp(int value){return Math.Max(0,Math.Min(100,value));}
        internal static short Scale(short sample,int level){
            int scaled=sample*level;
            return (short)((scaled+(scaled>=0?50:-50))/100);
        }
        internal static void Validate(byte[] wave){
            if(!RendererWave.IsValid(wave))
                throw new InvalidDataException("Expected a canonical 24 kHz mono PCM16 WAV.");
        }
        internal static byte[] Adjust(byte[] wave,int volume){
            Validate(wave);volume=Clamp(volume);
            byte[] scaled=(byte[])wave.Clone();
            for(int i=RendererWave.HeaderBytes;i<wave.Length;i+=RendererWave.BlockAlign){
                short v=Scale(BitConverter.ToInt16(wave,i),volume);
                scaled[i]=(byte)v;scaled[i+1]=(byte)(v>>8);
            }
            return scaled;
        }
    }
}
