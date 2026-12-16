"""BilaVoice Trit: untrained experimental teacher-forced codec-token Student.
Training workstation only: install PyTorch yourself. No audio waveform generation here.
The input text IDs MUST come from the pinned teacher phoneme tokenizer (not CVSS IDs).
"""
from dataclasses import dataclass
import torch
from torch import nn
import torch.nn.functional as F

@dataclass(frozen=True)
class Config:
    text_vocab:int=419
    width:int=384
    layers:int=6
    heads:int=6
    ffn:int=768
    codebooks:int=16
    audio_vocab:int=1024
    rank:int=64
    speaker_dim:int=192
    max_text:int=512
    max_frames:int=256

class TritLinear(nn.Linear):
    def forward(self,x):
        w=self.weight
        # Per-output-row ternary STE; bias and activations remain float.
        threshold=.7*w.detach().abs().mean(dim=1,keepdim=True)
        q=torch.where(w.detach()>threshold,1.,torch.where(w.detach()<-threshold,-1.,0.))
        scale=(w.detach().abs()*q.abs()).sum(dim=1,keepdim=True)/q.abs().sum(dim=1,keepdim=True).clamp_min(1)
        w_ste=w+(q*scale-w).detach()
        return F.linear(x,w_ste,self.bias)

class Attn(nn.Module):
    def __init__(self,c):
        super().__init__();self.h=c.heads;self.d=c.width//c.heads
        self.q=TritLinear(c.width,c.width);self.k=TritLinear(c.width,c.width);self.v=TritLinear(c.width,c.width);self.o=TritLinear(c.width,c.width)
    def forward(self,x,mem,causal=False):
        b,t,d=x.shape
        def split(z):return z.reshape(b,z.shape[1],self.h,self.d).transpose(1,2)
        y=F.scaled_dot_product_attention(split(self.q(x)),split(self.k(mem)),split(self.v(mem)),is_causal=causal)
        return self.o(y.transpose(1,2).reshape(b,t,d))

class Block(nn.Module):
    def __init__(self,c):
        super().__init__();self.selfatt=Attn(c);self.cross=Attn(c);self.n1=nn.LayerNorm(c.width);self.n2=nn.LayerNorm(c.width);self.n3=nn.LayerNorm(c.width)
        self.ff=nn.Sequential(TritLinear(c.width,c.ffn),nn.GELU(),TritLinear(c.ffn,c.width))
    def forward(self,x,mem):
        z=self.n1(x);x=x+self.selfatt(z,z,True);x=x+self.cross(self.n2(x),mem);return x+self.ff(self.n3(x))

class Student(nn.Module):
    def __init__(self,c=Config()):
        super().__init__();self.c=c
        self.text=nn.Embedding(c.text_vocab,c.width);self.text_pos=nn.Embedding(c.max_text,c.width)
        self.audio=nn.Parameter(torch.randn(c.codebooks,c.audio_vocab,c.rank)*.02)
        self.audio_projection=TritLinear(c.rank,c.width);self.frame_pos=nn.Embedding(c.max_frames,c.width)
        self.start=nn.Parameter(torch.zeros(1,1,c.width));self.speaker=TritLinear(c.speaker_dim,c.width)
        self.blocks=nn.ModuleList(Block(c) for _ in range(c.layers));self.norm=nn.LayerNorm(c.width)
        self.head=TritLinear(c.width,c.codebooks*c.rank)
    def forward(self,ids,targets,speaker):
        c=self.c;b,t,n=targets.shape
        if n!=c.codebooks or not 1<=t<=c.max_frames or not 1<=ids.shape[1]<=c.max_text:raise ValueError("shape exceeds research profile")
        # No future frame tokens: prefix with BOS, shift targets by one.
        cb=torch.arange(c.codebooks,device=ids.device).view(1,1,-1)
        prev=self.audio[cb,targets[:,:-1,:]].mean(dim=2)
        x=torch.cat((self.start.expand(b,-1,-1),self.audio_projection(prev)),dim=1)
        x=x+self.frame_pos(torch.arange(t,device=ids.device))[None]+self.speaker(speaker)[:,None]
        mem=self.text(ids)+self.text_pos(torch.arange(ids.shape[1],device=ids.device))[None]
        for block in self.blocks:x=block(x,mem)
        z=self.head(self.norm(x)).reshape(b,t,c.codebooks,c.rank)
        # Shared input/output factorized audio code table; predicts codebooks in parallel.
        return torch.einsum("btnr,nvr->btnv",z,self.audio)

def smoke():
    torch.manual_seed(7)
    c=Config(width=48,layers=1,heads=6,ffn=64,rank=8,max_frames=8,max_text=8)
    m=Student(c);ids=torch.tensor([[1,3,7]]);codes=torch.randint(0,c.audio_vocab,(1,4,c.codebooks));speaker=torch.zeros(1,c.speaker_dim)
    logits=m(ids,codes,speaker)
    assert logits.shape==(1,4,16,1024)
    loss=F.cross_entropy(logits.reshape(-1,c.audio_vocab),codes.reshape(-1))
    loss.backward()
    assert torch.isfinite(loss) and m.head.weight.grad is not None
    # Changing frame 2 cannot change prediction at frame 2 or earlier.
    with torch.no_grad():
        changed=codes.clone();changed[:,2,:]=(changed[:,2,:]+1)%c.audio_vocab
        assert torch.allclose(m(ids,codes,speaker)[:,:3],m(ids,changed,speaker)[:,:3],atol=1e-5)
    print("Student synthetic forward/backward/causality PASS; not audio or trained model")
if __name__=="__main__":smoke()
