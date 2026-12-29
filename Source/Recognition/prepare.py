from pathlib import Path
from urllib.request import urlretrieve
import os
import subprocess
import cv2
import numpy as np
from paddleocr import PaddleOCR
import onnxruntime as ort
from usearch.index import Index
from worker import ROOT, features, read_text

ROOT.mkdir(parents=True, exist_ok=True)
model = ROOT / "dino.onnx"
if not model.exists():
    temp = model.with_suffix(".partial")
    urlretrieve("https://huggingface.co/Xenova/dinov2-small/resolve/main/onnx/model.onnx", temp)
    temp.replace(model)
# Fetch the packaged language models during setup, before any scan is opened.
PaddleOCR(lang="en", use_gpu=False, use_angle_cls=False, show_log=False,
          det_model_dir=str(ROOT/"det"), rec_model_dir=str(ROOT/"rec"), cls_model_dir=str(ROOT/"cls"))
sample = np.full((468,336,3), 245, np.uint8)
cv2.putText(sample, "Forest", (25,55), cv2.FONT_HERSHEY_SIMPLEX, 1, (0,0,0), 2)
vector, *_ = features(ort.InferenceSession(str(model), providers=["CPUExecutionProvider"]), sample)
index = Index(ndim=len(vector)//4, metric="cos")
index.add(1, np.frombuffer(vector,np.float32))
assert len(index.search(np.frombuffer(vector,np.float32),1)) == 1
read_text(sample)
