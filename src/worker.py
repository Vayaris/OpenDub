"""Local speech analysis and music bed. No media upload."""
import json, os, sys, pathlib, subprocess
from pathlib import Path
os.environ['HF_HUB_DISABLE_TELEMETRY']='1'
os.environ['HF_HUB_DISABLE_SYMLINKS_WARNING']='1'
os.environ['PYTHONUTF8']='1'
def assign_roles(words,samples,count):
    import hashlib, numpy as np, sherpa_onnx
    from scipy.cluster.hierarchy import linkage,cut_tree
    model=speaker_model()
    engine=sherpa_onnx.SpeakerEmbeddingExtractor(sherpa_onnx.SpeakerEmbeddingExtractorConfig(model=str(model),num_threads=2))
    turns=[]
    for w in words:
        if not turns or w['inUs']-turns[-1][-1]['outUs']>380000 or w['inUs']-turns[-1][0]['inUs']>3200000:
            turns.append([])
        turns[-1].append(w)
    vectors=[]
    for turn in turns:
        a,b=turn[0]['inUs'],turn[-1]['outUs']
        extra=max(0,(850000-(b-a))//2)
        clip=samples[max(0,int((a-extra)*.016)):int((b+extra)*.016)]
        stream=engine.create_stream()
        stream.accept_waveform(16000,clip)
        stream.input_finished()
        if not engine.is_ready(stream):return
        vectors.append(engine.compute(stream))
    if len(vectors)<2:return
    tree=linkage(np.asarray(vectors),method='average',metric='cosine')
    labels=cut_tree(tree,n_clusters=min(count,len(turns))).ravel()
    seen={}
    for turn,label in zip(turns,labels):
        speaker=seen.setdefault(int(label),'abcdefgh'[min(7,len(seen))])
        for w in turn:w['speaker']=speaker


def local_model(name):
    import hashlib
    pins={
        'base':('ebe41f70d5b6dfa9166e2c581c45c9c0cfc57b66','d01c3014881c9c6f3133c182f3d2887eb6ca1c789a7538c5c007196857a0a6a9'),
        'small':('536b0662742c02347bc0e980a01041f333bce120','3e305921506d8872816023e4c273e75d2419fb89b24da97b4fe7bce14170d671')}
    if name not in pins or 'OD_DATA' not in os.environ:return name
    revision,digest=pins[name]
    folder=Path(os.environ['OD_DATA'])/'hf'/'hub'/('models--Systran--faster-whisper-'+name)/'snapshots'/revision
    if not (folder/'model.bin').is_file() and os.getenv('HF_HUB_OFFLINE')!='1':
        from huggingface_hub import snapshot_download
        folder=Path(snapshot_download('Systran/faster-whisper-'+name,revision=revision,
            allow_patterns=['model.bin','config.json','vocabulary.txt','tokenizer.json']))
    with (folder/'model.bin').open('rb') as binary:
        if hashlib.file_digest(binary,'sha256').hexdigest()!=digest:
            raise ValueError('SHA-256: Whisper '+name)
    return str(folder)

def words(src,model):
    import tempfile
    cuda=Path(os.environ["OD_DATA"])/"cuda"/"nvidia"/"cublas"/"bin"
    if os.name=="nt" and cuda.is_dir() and os.getenv("OD_DEVICE")=="cuda":
        dll_directory=os.add_dll_directory(str(cuda))
        os.environ["PATH"]=str(cuda)+os.pathsep+os.environ.get("PATH","")
    from faster_whisper import WhisperModel
    import numpy as np
    model_path=local_model(model)
    def load(device):
        return WhisperModel(model_path,local_files_only=os.getenv('HF_HUB_OFFLINE')=='1',device=device,compute_type="float16" if device=="cuda" else "int8")
    with tempfile.TemporaryDirectory(dir=os.getenv('OD_TEMP')) as folder:
        raw=Path(folder)/'mono.f32'
        subprocess.run([os.getenv("OD_FFMPEG","ffmpeg"),"-v","error","-nostdin","-i",src,"-vn","-ar","16000","-ac","1","-f","f32le",str(raw)],check=True)
        if not raw.stat().st_size:raise ValueError('No audio')
        samples=np.memmap(raw,dtype='<f4',mode='r')
        try:
            if os.getenv("OD_DEVICE")=="cuda":
                try:
                    import ctranslate2
                    if ctranslate2.get_cuda_device_count()>0:
                        print("CUDA",flush=True)
                        return transcribe(load("cuda"),samples)
                except (RuntimeError, ValueError, OSError):
                    print("CUDA unavailable",flush=True)
            print("CPU",flush=True)
            return transcribe(load("cpu"),samples)
        finally:
            samples._mmap.close()

def transcribe(engine,samples):
    import math
    out=[]
    language=os.getenv('OD_LANGUAGE') or None
    step=16000*300
    for start in range(0,len(samples),step):
        left=max(0,start-32000)
        end=min(len(samples),start+step)
        clip=samples[left:end+32000].copy()
        segments,info=engine.transcribe(clip,language=language,word_timestamps=True,beam_size=3,vad_filter=True)
        for s in segments:
            for w in s.words or []:
                text=w.word.strip()
                a=left+round(w.start*16000)
                b=left+round(w.end*16000)
                if text and b>a and start<=(a+b)/2<end:
                    out.append(dict(id=str(len(out)),inUs=round(a*62.5),outUs=round(b*62.5),speaker='a',text=text,confidence=round(float(w.probability),3)))
            print(f'{min(99,math.floor(100*(left+s.end*16000)/len(samples)))}%',flush=True)
        if out and not language:language=info.language
    if not out:raise ValueError('No speech detected')
    count=int(os.getenv('OD_VOICES','1'))
    if 2<=count<=8:assign_roles(out,samples,count)
    print('100%',flush=True)
    return out


def bed(src,dest,ff):
    import numpy as np, onnxruntime as ort, hashlib, urllib.request, wave
    from scipy.signal import stft,istft
    model=bed_model()
    opt=ort.SessionOptions()
    opt.intra_op_num_threads=4
    net=ort.InferenceSession(str(model),opt,providers=['CPUExecutionProvider'])
    tmp=Path(dest).parent
    wav=tmp/'bed.wav'
    pcm=tmp/'source.raw'
    subprocess.run([ff,'-v','error','-y','-i',src,'-vn','-ar','44100','-ac','2','-f','f32le',str(pcm)],check=True)
    data=np.memmap(pcm,dtype='<f4',mode='r').reshape(-1,2)
    size=255*1024
    margin=16384
    step=size-2*margin
    opts=dict(nperseg=6144,noverlap=5120)
    with wave.open(str(wav),'wb') as out:
        out.setparams((2,2,44100,0,'NONE',''))
        for i in range(0,len(data),step):
            a=max(i-margin,0)
            b=min(i+step+margin,len(data))
            x=np.zeros((2,size),np.float32)
            x[:,a-i+margin:b-i+margin]=data[a:b].T
            spec=stft(x,**opts)[2][:,:3072]*3072
            inp=np.stack([spec.real,spec.imag],axis=1).reshape(1,4,3072,256)
            inp[:,:,:3]=0
            y=net.run(None,{net.get_inputs()[0].name:inp})[0][0]
            z=np.pad(y[::2]+1j*y[1::2],((0,0),(0,1),(0,0)))
            audio=istft(z/3072,**opts)[1][:,margin:margin+min(step,len(data)-i)]
            out.writeframes(np.clip(audio.T*1.022*32767,-32768,32767).astype('<i2').tobytes())
            print(f'{min(100,100*(i+step)/len(data)):.0f}%',flush=True)
    subprocess.run([ff,'-v','error','-y','-i',str(wav),'-c:a','aac','-b:a','192k',dest],check=True)
    del data
    pcm.unlink()
    wav.unlink()
def speaker_model():
    import hashlib
    model=Path(os.environ['OD_DATA'])/'speaker.onnx'
    if not model.is_file() and os.getenv('HF_HUB_OFFLINE')!='1':
        import urllib.request
        model.parent.mkdir(parents=True,exist_ok=True)
        tmp=model.with_suffix('.partial')
        urllib.request.urlretrieve('https://github.com/k2-fsa/sherpa-onnx/releases/download/speaker-recongition-models/3dspeaker_speech_campplus_sv_en_voxceleb_16k.onnx',tmp)
        if hashlib.sha256(tmp.read_bytes()).hexdigest()!='98daf9bcf1c8abf3db374fec4c27a5eda7c58705bb3f180d057b085a72a88bb5':
            raise ValueError('Speaker model checksum mismatch')
        tmp.replace(model)
    if hashlib.sha256(model.read_bytes()).hexdigest()!='98daf9bcf1c8abf3db374fec4c27a5eda7c58705bb3f180d057b085a72a88bb5':
        raise ValueError('Speaker model checksum mismatch')
    return model

def bed_model():
    import hashlib,urllib.request
    folder=Path(os.environ.get('OD_DATA',Path.home()/'.cache'/'opendub'))
    folder.mkdir(parents=True,exist_ok=True)
    model=folder/'HQ3.onnx'
    if not model.is_file():
        if os.getenv("HF_HUB_OFFLINE")=="1":raise FileNotFoundError("HQ3.onnx")
        f=folder/'download.tmp'
        urllib.request.urlretrieve('https://github.com/TRvlvr/model_repo/releases/download/all_public_uvr_models/UVR-MDX-NET-Inst_HQ_3.onnx',f)
        f.replace(model)
    if hashlib.sha256(model.read_bytes()).hexdigest()!='317554b07fe1ea5279a77f2b1520a41ea4b93432560c4ffd08792c30fddf9adc':
        raise ValueError('Model checksum mismatch')
    return model

def fetch(name):
    if name=="speaker":speaker_model()
    elif name=="HQ3":bed_model()
    elif name in ("base","small"):local_model(name)
    else:raise ValueError("Unknown model")
    print("100%",flush=True)

if __name__=='__main__':
    mode,src,dest,opt=sys.argv[1:]
    if mode=='probe':
        import ctranslate2,ctypes
        gpu=Path(os.environ["OD_DATA"])/"cuda"/"nvidia"/"cublas"/"bin"
        with os.add_dll_directory(str(gpu)):
            ctypes.WinDLL(str(gpu/"cublas64_12.dll"))
            if not ctranslate2.get_cuda_device_count():raise RuntimeError("No compatible CUDA device")
    elif mode=='fetch':fetch(opt)
    elif mode in ('asr','clip'):Path(dest).write_text(json.dumps(words(src,opt)),encoding='utf8')
    else:bed(src,dest,opt)
