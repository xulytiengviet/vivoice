"""Opt-in training on local, authorized, pre-extracted official Turbo codes.
Does not extract voice data, call clone APIs, download models, or publish weights.
"""
import argparse
import json
import math
from pathlib import Path
import torch
import torch.nn.functional as F
from student import Student, Config

TEACHER_REVISION="e5013a1cadc2c754e292edc89bc7da0abfb42c96"
def load(path,tokenizer_sha,codec_sha,model_sha,c):
    samples=[]
    for line in Path(path).read_text(encoding="utf-8").splitlines():
        if not line.strip():continue
        x=json.loads(line)
        if x.get("teacher")!="VieNeu-TTS-v3-Turbo" or x.get("teacher_code_revision")!=TEACHER_REVISION or x.get("teacher_model_sha256")!=model_sha or x.get("tokenizer_sha256")!=tokenizer_sha or x.get("codec_sha256")!=codec_sha:
            raise ValueError("Teacher code/model/tokenizer/codec mismatch")
        if x.get("authorized_training") is not True or not x.get("rights_reference"):
            raise ValueError("Training permission must be documented")
        if x.get("split") not in ("train","validation") or not x.get("speaker_id") or not x.get("content_id") or not x.get("raw_text") or not x.get("sea_phones"):
            raise ValueError("Missing split, text, phones, provenance")
        ids=x["text_ids"];frames=x["audio_codes"];speaker=x["speaker"]
        if not 1<=len(ids)<=c.max_text or not all(type(i)==int and 0<=i<c.text_vocab for i in ids):
            raise ValueError("Invalid text tokens")
        if not 1<=len(frames)<=c.max_frames or not all(len(row)==c.codebooks and all(type(i)==int and 0<=i<c.audio_vocab for i in row) for row in frames):
            raise ValueError("Invalid codebook tokens")
        if len(speaker)!=c.speaker_dim or not all(isinstance(i,(float,int)) and math.isfinite(i) for i in speaker):
            raise ValueError("Invalid speaker vector")
        samples.append(x)
    train=[x for x in samples if x["split"]=="train"];val=[x for x in samples if x["split"]=="validation"]
    if not train or not val:raise ValueError("Both train and validation required")
    for field in ("speaker_id","content_id"):
        if {x[field] for x in train}&{x[field] for x in val}:raise ValueError(f"Split leakage: {field}")
    return train,val

def main():
    p=argparse.ArgumentParser()
    p.add_argument("manifest");p.add_argument("checkpoint")
    p.add_argument("--tokenizer-sha256",required=True);p.add_argument("--codec-sha256",required=True);p.add_argument("--model-sha256",required=True)
    p.add_argument("--confirm-authorized",action="store_true",required=True)
    p.add_argument("--epochs",type=int,default=1);p.add_argument("--device",default="cpu");p.add_argument("--lr",type=float,default=1e-4)
    a=p.parse_args()
    for value in (a.tokenizer_sha256,a.codec_sha256,a.model_sha256):
        if len(value)!=64 or not all(ch in "0123456789abcdef" for ch in value):raise ValueError("Use verified lowercase SHA256")
    if a.epochs<1 or a.epochs>1000 or not 0<a.lr<=.01:raise ValueError("Invalid training options")
    c=Config();train,val=load(a.manifest,a.tokenizer_sha256,a.codec_sha256,a.model_sha256,c)
    torch.manual_seed(7);device=torch.device(a.device);model=Student(c).to(device);opt=torch.optim.AdamW(model.parameters(),lr=a.lr)
    def loss_for(x):
        ids=torch.tensor([x["text_ids"]],device=device,dtype=torch.long)
        codes=torch.tensor([x["audio_codes"]],device=device,dtype=torch.long)
        speaker=torch.tensor([x["speaker"]],device=device,dtype=torch.float32)
        logits=model(ids,codes,speaker);return F.cross_entropy(logits.reshape(-1,c.audio_vocab),codes.reshape(-1))
    for epoch in range(a.epochs):
        model.train();tl=[]
        for x in train:
            opt.zero_grad(set_to_none=True);loss=loss_for(x);loss.backward()
            torch.nn.utils.clip_grad_norm_(model.parameters(),1.0,error_if_nonfinite=True);opt.step();tl.append(float(loss.detach()))
        model.eval()
        with torch.no_grad():vl=[float(loss_for(x)) for x in val]
        print(json.dumps({"epoch":epoch+1,"train_ce":sum(tl)/len(tl),"validation_ce":sum(vl)/len(vl),"status":"codec-token CE, not speech quality"}))
    path=Path(a.checkpoint)
    if path.exists():raise FileExistsError("Refuse overwrite")
    path.parent.mkdir(parents=True,exist_ok=True)
    with path.open("xb") as f:torch.save({"model":model.state_dict(),"config":vars(c),"teacher_code_revision":TEACHER_REVISION,"teacher_model_sha256":a.model_sha256,"tokenizer_sha256":a.tokenizer_sha256,"codec_sha256":a.codec_sha256},f)
    print("Research training checkpoint saved locally; no waveform decoder/export included.")
if __name__=="__main__":main()
