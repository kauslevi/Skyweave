using System;
using System.IO;
using System.Runtime.InteropServices;

namespace SkyVoice {
    // A short ring of fully owned buffers allows live gain changes without
    // touching any audio already in use by the Windows driver.
    internal sealed class VoiceOutput:IDisposable {
        [StructLayout(LayoutKind.Sequential,Pack=2)]
        struct Format {
            public ushort type,channels;
            public uint rate,bytesPerSecond;
            public ushort alignment,bits,extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Header {
            public IntPtr data;
            public uint size,recorded;
            public IntPtr user;
            public uint flags,loops;
            public IntPtr next,reserved;
        }
        [DllImport("winmm.dll")]static extern uint waveOutOpen(out IntPtr device,uint which,ref Format format,IntPtr callback,IntPtr user,uint flags);
        [DllImport("winmm.dll")]static extern uint waveOutPrepareHeader(IntPtr device,IntPtr header,uint size);
        [DllImport("winmm.dll")]static extern uint waveOutUnprepareHeader(IntPtr device,IntPtr header,uint size);
        [DllImport("winmm.dll")]static extern uint waveOutWrite(IntPtr device,IntPtr header,uint size);
        [DllImport("winmm.dll")]static extern uint waveOutReset(IntPtr device);
        [DllImport("winmm.dll")]static extern uint waveOutClose(IntPtr device);
        const int Samples=960,Slots=4;
        static readonly uint HeaderSize=(uint)Marshal.SizeOf(typeof(Header));
        static readonly int FlagsOffset=Marshal.OffsetOf(typeof(Header),"flags").ToInt32();
        readonly IntPtr[] heads=new IntPtr[Slots],data=new IntPtr[Slots];
        readonly bool[] prepared=new bool[Slots];
        readonly short[] buffer=new short[Samples];
        readonly byte[] wave;
        IntPtr device;
        int pos=RendererWave.HeaderBytes,index,previous;
        static void Check(uint result){if(result!=0)throw new IOException("Speech playback error "+result);}
        internal VoiceOutput(byte[] bytes,int level){
            VoiceGain.Validate(bytes);wave=bytes;previous=VoiceGain.Clamp(level);
            var format=new Format{type=1,channels=1,rate=RendererWave.SampleRate,
                bytesPerSecond=RendererWave.ByteRate,alignment=RendererWave.BlockAlign,bits=16};
            IntPtr handle;
            Check(waveOutOpen(out handle,UInt32.MaxValue,ref format,IntPtr.Zero,IntPtr.Zero,0));
            device=handle;
            try{
                for(int i=0;i<Slots;i++){
                    data[i]=Marshal.AllocHGlobal(Samples*2);
                    heads[i]=Marshal.AllocHGlobal((int)HeaderSize);
                    Marshal.StructureToPtr(new Header{data=data[i],size=Samples*2},heads[i],false);
                    Check(waveOutPrepareHeader(device,heads[i],HeaderSize));
                    prepared[i]=true;
                }
                Pump(level);
            }catch{Dispose();throw;}
        }
        bool Queued(int i){return (Marshal.ReadInt32(heads[i],FlagsOffset)&16)!=0;}
        internal bool Pump(int level){
            if(device==IntPtr.Zero)return false;
            level=VoiceGain.Clamp(level);
            while(pos<wave.Length && !Queued(index)){
                int n=Math.Min((wave.Length-pos)/2,Samples);
                for(int i=0;i<n;i++){
                    // Five millisecond transition between adjacent gains.
                    int gain=i<120?previous+(level-previous)*(i+1)/120:level;
                    buffer[i]=VoiceGain.Scale(BitConverter.ToInt16(wave,pos+2*i),gain);
                }
                if(n<Samples)Array.Clear(buffer,n,Samples-n);
                previous=level;
                Marshal.Copy(buffer,0,data[index],Samples);
                Check(waveOutWrite(device,heads[index],HeaderSize));
                pos+=2*n;index=(index+1)%Slots;
            }
            if(pos<wave.Length)return true;
            for(int i=0;i<Slots;i++)if(Queued(i))return true;
            return false;
        }
        public void Dispose(){
            if(device==IntPtr.Zero)return;
            waveOutReset(device);
            for(int i=0;i<Slots;i++){
                if(prepared[i] && waveOutUnprepareHeader(device,heads[i],HeaderSize)!=0)continue;
                if(heads[i]!=IntPtr.Zero)Marshal.FreeHGlobal(heads[i]);
                if(data[i]!=IntPtr.Zero)Marshal.FreeHGlobal(data[i]);
            }
            waveOutClose(device);device=IntPtr.Zero;
        }
    }
}
