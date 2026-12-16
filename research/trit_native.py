"""BilaVoice Trit research: use an explicitly authorized local CDCABI binary.
No binary, checkpoint, third-party converter or automatic model download is shipped.
"""
import argparse
import ctypes as C
import hashlib
import math
from pathlib import Path

I8=C.c_int8
U8=C.c_uint8
I32=C.c_int32
SIZE=C.c_size_t

class CDC:
    def __init__(self, library: str, expected_sha256: str):
        path=Path(library).resolve(strict=True)
        if hashlib.sha256(path.read_bytes()).hexdigest()!=expected_sha256.lower():
            raise ValueError("CDCABI binary digest mismatch")
        self.lib=C.CDLL(str(path))
        sigs={
            "cdc_get_interface_version":([],C.c_uint32),
            "cdc_is_compatible":([C.c_uint32,C.c_uint64],C.c_int),
            "cdc_b27_encode":([U8,C.POINTER(I8)],C.c_int),
            "cdc_b27_decode":([C.POINTER(I8),C.POINTER(U8)],C.c_int),
            "cdc_t5_size":([SIZE],SIZE),
            "cdc_t5_pack":([C.POINTER(I8),SIZE,C.POINTER(U8),SIZE],C.c_int),
            "cdc_t5_unpack":([C.POINTER(U8),SIZE,C.POINTER(I8),SIZE],C.c_int),
            "cdc_t5_matvec_i8":([C.POINTER(I8),C.POINTER(U8),SIZE,SIZE,SIZE,C.POINTER(I32),SIZE],C.c_int),
        }
        for name,(args,ret) in sigs.items():
            f=getattr(self.lib,name);f.argtypes=args;f.restype=ret
        if self.lib.cdc_is_compatible(0x200,1|4|16|32)!=1:
            raise RuntimeError("CDCABI discovery/T5/matvec not compatible")
    @staticmethod
    def ok(code):
        if code!=0: raise ValueError(f"CDCABI rejected input ({code})")
    def base27(self,s):
        out=[]
        for symbol in s:
            if symbol not in "abcdefghijklmnopqrstuvwxyz ":raise ValueError("B27 domain: lowercase letters and space; keep Unicode separate")
            v=(I8*3)()
            self.ok(self.lib.cdc_b27_encode(ord(symbol),v))
            out.append(tuple(v))
        return out
    def pack(self,trits):
        if not trits or any(type(v)!=int or v not in (-1,0,1) for v in trits):raise ValueError("nonempty trits required")
        n=len(trits);p=(U8*self.lib.cdc_t5_size(n))()
        self.ok(self.lib.cdc_t5_pack((I8*n)(*trits),n,p,len(p)))
        return bytes(p)
    def unpack(self,payload,n):
        if n<1 or len(payload)!=(n+4)//5:raise ValueError("length mismatch")
        p=(U8*len(payload)).from_buffer_copy(payload);out=(I8*n)()
        self.ok(self.lib.cdc_t5_unpack(p,len(p),out,n))
        return list(out)
    def matvec(self,x,packed,rows):
        if not x or not all(type(v)==int and -128<=v<=127 for v in x) or rows<1 or len(packed)!=rows*((len(x)+4)//5):raise ValueError("input/shape mismatch")
        p=(U8*len(packed)).from_buffer_copy(packed);out=(I32*rows)()
        self.ok(self.lib.cdc_t5_matvec_i8((I8*len(x))(*x),p,len(p),rows,len(x),out,rows))
        return list(out)

def ternary_row(weights):
    """Simple threshold/mean-absolute nonzero scale, not a speech quality claim."""
    if not weights or not all(math.isfinite(w) for w in weights):raise ValueError("finite weights required")
    threshold=.7*sum(abs(w) for w in weights)/len(weights)
    q=[1 if w>threshold else -1 if w<-threshold else 0 for w in weights]
    chosen=[abs(w) for w,t in zip(weights,q) if t]
    return q, sum(chosen)/len(chosen) if chosen else 0.

def smoke(cdc):
    trits=[-1,1,0,1,-1,1,0]
    assert cdc.unpack(cdc.pack(trits),len(trits))==trits
    rows=[trits,[1,0,-1,-1,0,1,1]]
    x=[-128,127,-8,14,3,0,99]
    assert cdc.matvec(x,b"".join(cdc.pack(r) for r in rows),len(rows))==[sum(a*b for a,b in zip(x,r)) for r in rows]
    assert len(set(cdc.base27("abcdefghijklmnopqrstuvwxyz ")))==27
    try:cdc.unpack(bytes([243,0]),7)
    except ValueError:pass
    else:raise AssertionError("invalid byte accepted")
    q,scale=ternary_row([-4.,-.1,0.,.1,4.])
    assert q==[-1,0,0,0,1] and scale==4.
    print("CDCABI Base27/T5 packed matvec + ternary quantization: PASS (numeric only)")
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("library");p.add_argument("sha256")
    a=p.parse_args();smoke(CDC(a.library,a.sha256))
