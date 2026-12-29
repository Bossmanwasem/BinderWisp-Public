"""Offline retrieval worker. stdout is reserved for the one JSON reply."""
from functools import lru_cache
import contextlib
import hashlib
import json
import os
from pathlib import Path
import re
import sqlite3
import sys

import cv2
import numpy as np
import onnxruntime as ort
from usearch.index import Index

ROOT = Path(os.environ["LOCALAPPDATA"]) / "BinderWisp Public" / "Recognition"
SIZE = (336, 468)


def align(image):
    gray = cv2.cvtColor(image, cv2.COLOR_BGR2GRAY)
    edges = cv2.Canny(cv2.GaussianBlur(gray, (5, 5), 0), 40, 120)
    contours, _ = cv2.findContours(edges, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
    for contour in sorted(contours, key=cv2.contourArea, reverse=True)[:4]:
        points = cv2.approxPolyDP(contour, .025 * cv2.arcLength(contour, True), True)
        if len(points) != 4 or cv2.contourArea(points) < gray.size * .65:
            continue
        p = points.reshape(4, 2).astype("float32")
        sums, diff = p.sum(axis=1), p[:, 1] - p[:, 0]
        corners = [sums.argmin(), diff.argmin(), sums.argmax(), diff.argmax()]
        if len(set(corners)) != 4:
            continue
        target = np.float32([[0, 0], [335, 0], [335, 467], [0, 467]])
        return cv2.warpPerspective(image, cv2.getPerspectiveTransform(p[corners], target), SIZE)
    return cv2.resize(image, SIZE, interpolation=cv2.INTER_AREA)


def embed(session, patch):
    rgb = cv2.cvtColor(cv2.resize(patch, (224, 224)), cv2.COLOR_BGR2RGB) / 255.
    rgb = (rgb - [.485, .456, .406]) / [.229, .224, .225]
    result = session.run(None, {session.get_inputs()[0].name: rgb.transpose(2, 0, 1)[None].astype("float32")})
    tokens = next(t for t in result if t.ndim == 3)
    vec = tokens[0, 0]
    return vec / max(np.linalg.norm(vec), 1e-8)


def features(session, image):
    card = align(image)
    art = card[62:246, 26:310]
    gray = cv2.cvtColor(art, cv2.COLOR_BGR2GRAY)
    freq = cv2.dct(cv2.resize(gray, (32, 32)).astype("float32"))[:8, :8]
    phash = np.packbits(freq > np.median(freq)).tobytes()
    _, sift = cv2.SIFT_create(nfeatures=90).detectAndCompute(gray, None)
    descriptors = b"" if sift is None else sift.astype("uint8").tobytes()
    # Keep illustration identity dominant when printings have different frames.
    vector = np.concatenate((embed(session, art) * .84, embed(session, card) * .54))
    mono = cv2.cvtColor(card, cv2.COLOR_BGR2GRAY)
    template = np.concatenate((cv2.resize(mono[242:277, 270:325], (32, 20)),
                               cv2.resize(mono[:, :20], (32, 20))))
    return vector.astype("float32").tobytes(), phash, descriptors, template.tobytes()


@lru_cache(maxsize=1)
def paddle_engine():
    from paddleocr import PaddleOCR
    for model in ("det", "rec", "cls"):
        if not (ROOT / model / "inference.pdmodel").is_file():
            raise RuntimeError("Missing local OCR model. Run recognition setup again.")
    engine = PaddleOCR(lang="en", use_gpu=False, use_angle_cls=False, show_log=False,
                       det_model_dir=str(ROOT / "det"), rec_model_dir=str(ROOT / "rec"), cls_model_dir=str(ROOT / "cls"))
    return engine


def read_text(image):
    import pytesseract
    engine = paddle_engine()
    lines = engine.ocr(image, cls=False)[0] or []
    paddle = " ".join(item[1][0] for item in lines if item[1][1] >= .6)
    exe = ROOT / "tesseract-path.txt"
    pytesseract.pytesseract.tesseract_cmd = exe.read_text(encoding="utf-8-sig").strip()
    gray = cv2.cvtColor(image, cv2.COLOR_BGR2GRAY)
    return [paddle, pytesseract.image_to_string(gray, lang="eng", config="--psm 11", timeout=20)]


@lru_cache(maxsize=1)
def vision_session():
    return ort.InferenceSession(str(ROOT / "dino.onnx"), providers=["CPUExecutionProvider"])

def run(req):
    session = vision_session()
    image = cv2.imdecode(np.fromfile(req["image"], np.uint8), cv2.IMREAD_COLOR)
    image = np.rot90(image, -(req["rotation"] // 90) % 4).copy()
    db = sqlite3.connect(Path(req["folder"]) / "recognition-v1.sqlite", timeout=20)
    db.execute("""CREATE TABLE IF NOT EXISTS examples
               (key TEXT UNIQUE, print TEXT, name TEXT, number TEXT, setcode TEXT,
                vector BLOB, hash BLOB, sift BLOB, template BLOB)""")
    def save(key, meta, features_):
        db.execute("INSERT OR REPLACE INTO examples VALUES (?,?,?,?,?,?,?,?,?)",
                   (key, meta["id"], meta["name"], meta["number"], meta["set"], *features_))
    query = features(session, image)
    if req["confirmed"]:
        key = "confirmed:" + hashlib.sha256(image.tobytes()).hexdigest()
        save(key, req["confirmed"], query)
        db.commit()
        return []
    pending = 0
    for meta in req["refs"]:
        if db.execute("SELECT 1 FROM examples WHERE key=?", (meta["id"],)).fetchone():
            continue
        ref = cv2.imdecode(np.fromfile(meta["path"], np.uint8), cv2.IMREAD_COLOR)
        if ref is not None:
            save(meta["id"], meta, features(session, ref))
            db.commit()
            pending += 1
            if pending >= 8:
                break
    exact = db.execute("SELECT print FROM examples WHERE key=?", ("confirmed:" + hashlib.sha256(image.tobytes()).hexdigest(),)).fetchone()
    rows = db.execute("SELECT rowid,print,vector,hash FROM examples").fetchall()
    if req.get("allowed") is not None:
        allowed = set(req["allowed"])
        rows = [row for row in rows if row[1] in allowed]
        if exact and exact[0] not in allowed:
            exact = None
    if not rows:
        return []
    vec = np.frombuffer(query[0], np.float32)
    index = Index(ndim=len(vec), metric="cos", dtype="f32")
    ids = np.array([r[0] for r in rows], np.uint64)
    index.add(ids, np.stack([np.frombuffer(r[2], np.float32) for r in rows]))
    matches = index.search(vec, min(len(rows), 32))
    fingerprints = np.frombuffer(b"".join(row[3] for row in rows), np.uint8).reshape(-1, 8)
    distances = np.unpackbits(fingerprints ^ np.frombuffer(query[1], np.uint8), axis=1).sum(axis=1) / 64
    hashes = dict(zip(ids.tolist(), distances))
    nearest = np.argsort(distances, kind="stable")[:16]
    candidates = set(map(int, matches.keys)) | set(map(int, ids[nearest]))
    texts = None
    scores = {}
    for key in candidates:
        ident, name, number, code, vector, descriptors, template = db.execute(
            "SELECT print,name,number,setcode,vector,sift,template FROM examples WHERE rowid=?", (key,)).fetchone()
        reference = np.frombuffer(vector, np.float32)
        cosine = np.dot(vec, reference) / max(np.linalg.norm(vec)*np.linalg.norm(reference), 1e-8)
        a,b = [np.frombuffer(v,np.uint8).reshape(-1,128).astype("float32") for v in (query[2],descriptors)]
        good = 0
        if len(a) and len(b) >= 2:
            good = sum(m.distance < .72*n.distance for m,n in cv2.BFMatcher().knnMatch(a,b,k=2))
        if cosine <= .63 and good < 8:
            continue
        if texts is None:
            texts = [re.findall(r"[a-z0-9]+", s.lower()) for s in read_text(image)]
        x,y = [np.frombuffer(v,np.uint8).reshape(40,32) for v in (query[3],template)]
        template_score = float(cv2.matchTemplate(x,y,cv2.TM_CCOEFF_NORMED)[0,0])
        title = re.findall(r"[a-z0-9]+", name.lower())
        votes = sum((bool(title) and " ".join(title) in " ".join(words)) +
                    (code.lower() in words and number.lower() in words) for words in texts)
        score = .56*cosine + .12*(1-hashes[key]) + .17*min(1,good/18) + .05*template_score + .025*votes
        if cosine > .63 or good >= 8:
            scores[ident] = max(scores.get(ident,0), float(score))
    ranked = sorted(scores, key=scores.get, reverse=True)
    if exact:
        ranked = [exact[0]] + [item for item in ranked if item != exact[0]]
    return ranked[:12]


def process_request(request, reply):
    with open(request, encoding="utf-8-sig") as stream:
        payload = json.load(stream)
    with contextlib.redirect_stdout(sys.stderr):
        result = run(payload)
    target = Path(reply)
    staging = target.with_suffix(".partial")
    staging.write_text(json.dumps(result), encoding="utf-8")
    staging.replace(target)


if __name__ == "__main__":
    if sys.argv[1] == "--serve":
        for line in sys.stdin:
            request, reply = json.loads(line)
            try:
                process_request(request, reply)
            except Exception as error:
                Path(reply + ".error").write_text(type(error).__name__ + ": " + str(error), encoding="utf-8")
    else:
        process_request(sys.argv[1], sys.argv[2])