// Source of the local Skyweave pipe adapter only. No third-party runtime or model is embedded.
// The same adapter is materialized only after the user requests installation.
namespace SkyVoice {
    internal static class KokoroAdapter {
        internal const string Source=@"""""""Offline speech renderer. A single parent process supplies lines through a private pipe.""""""
import base64
import io
import os
from pathlib import Path
import re
import sys
import wave

os.environ['OMP_NUM_THREADS']='4'
os.environ['OPENBLAS_NUM_THREADS']='1'
os.environ['MKL_NUM_THREADS']='1'
os.environ['HF_HUB_OFFLINE']='1'
os.environ['HF_HUB_DISABLE_TELEMETRY']='1'
os.environ['TRANSFORMERS_OFFLINE']='1'
import numpy as np
import onnxruntime as ort
if hasattr(ort,'disable_telemetry_events'):
    ort.disable_telemetry_events()
from kokoro_onnx import Kokoro

ROOT = Path(__file__).resolve().parent
VOICES = ('af_heart','af_bella','am_michael','am_fenrir','bf_emma','bm_george')
RATES = {-2:0.87, 0:0.98, 2:1.11, 4:1.24}

def load(folder=ROOT):
    opts = ort.SessionOptions()
    opts.intra_op_num_threads=4
    opts.inter_op_num_threads=1
    opts.add_session_config_entry('session.intra_op.allow_spinning','0')
    opts.add_session_config_entry('session.inter_op.allow_spinning','0')
    opts.log_severity_level=3
    sess = ort.InferenceSession(str(folder/'kokoro-v1.0.onnx'),opts,providers=['CPUExecutionProvider'])
    return Kokoro.from_session(sess, str(folder/'voices-v1.0.bin'))

def speak(model,voice,rate,text):
    if voice not in VOICES or rate not in RATES or len(text)>450 or not text.strip():
        raise ValueError(""Unsupported request"")
    text=text.replace('’',""'"").replace('—',', ').replace('…','.')
    text=re.sub(r'\b([248])K\b',r'\1 K',text,flags=re.I)
    text=re.sub(r'\bPNG(s?)\b',r'P N G\1',text,flags=re.I)
    samples,hz=model.create(text,voice=voice,speed=RATES[rate],lang='en-gb' if voice[0]=='b' else 'en-us')
    # Count every sample that will be flattened into PCM, before adding silence.
    if hz!=24000 or not 2000<np.size(samples)<hz*45 or not np.isfinite(samples).all(): raise ValueError('Invalid output')
    samples=np.asarray(samples,dtype=np.float32).reshape(-1)
    peak=float(np.max(np.abs(samples)))
    if peak<.001: raise ValueError('Silent output')
    # Keep natural phrasing and leave headroom. A small fade prevents edge clicks.
    samples=samples*min(2.1,.92/peak)
    samples[:120]*=np.linspace(0.,1.,120)
    samples[-240:]*=np.linspace(1.,0.,240)
    # RendererWave allows these 1,200 lead and 4,320 tail samples beyond the speech budget.
    pcm=bytes(2400)+(samples*32767).astype('<i2').tobytes()+bytes(8640)
    buf=io.BytesIO()
    with wave.open(buf,'wb') as out:
        out.setparams((1,2,hz,0,'NONE','not compressed'))
        out.writeframes(pcm)
    return buf.getvalue()

def main():
    # Reserve standard output for length-framed PCM WAVs only.
    channel=sys.stdout.buffer
    sys.stdout=sys.stderr
    model=load()
    for request in sys.stdin.buffer:
        try:
            voice,rate,data=request.strip().split(b' ',2)
            clip=speak(model,voice.decode('ascii'),int(rate),base64.b64decode(data,validate=True).decode('utf8'))
        except Exception:
            clip=b''
        channel.write(len(clip).to_bytes(4,'little'))
        channel.write(clip)
        channel.flush()

if __name__=='__main__': main()
";
    }
}
