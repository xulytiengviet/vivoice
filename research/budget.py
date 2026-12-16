"""Deterministic design budget, not a measured model/package size."""
import json
from pathlib import Path

MIB=1<<20
def t5(rows,cols):return rows*((cols+4)//5)+rows*4 # plus FP32 per-row scale
def estimate():
    d=384;ff=768;v=419;n=16;av=1024;r=64;l=6
    # 2 attention blocks (q/k/v/out), 2 FFN linear kernels, per decoder layer.
    core=l*(8*t5(d,d)+t5(ff,d)+t5(d,ff))
    core+=t5(d,r)+t5(d,192)+t5(n*r,d)
    # Non-quant weights use FP16 here; include known embeddings/bias/LayerNorm.
    fp16=2*(v*d+512*d+256*d+n*av*r+d+l*(8*d+ff+d+6*d)+d+d+n*r+2*d)
    targets={"student_t5_plus_fp16":core+fp16,"codec_decoder_budget":12*MIB,"clone_encoder_budget":9*MIB,"runtime_budget":7*MIB,"app_and_frontend_budget":5*MIB,"format_overhead_reserve":2*MIB}
    return {"status":"DESIGN_ESTIMATE_ONLY","teacher":"VieNeu-TTS-v3-Turbo","student_shape":{"layers":l,"width":d,"ffn":ff,"audio_rank":r},"bytes":targets,"total_mib":round(sum(targets.values())/MIB,3),"limit_mib":50,"includes_bundled_model":False,"note":"Codec/clone/runtime targets are research allocations, not existing compressed artifacts. Current MOSS decoder alone is about 42 MiB."}
if __name__=="__main__":print(json.dumps(estimate(),indent=2))
