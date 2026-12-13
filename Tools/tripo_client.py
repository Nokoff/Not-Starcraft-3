"""Minimal Tripo v3 client. Reads TRIPO_API_KEY from C:/code/OpenSC3/.env; never prints it."""
import json, sys, time, pathlib, urllib.request, uuid, mimetypes

BASE = "https://openapi.tripo3d.ai/v3"

def key():
    for line in pathlib.Path("C:/code/OpenSC3/.env").read_text().splitlines():
        if line.startswith("TRIPO_API_KEY="):
            return line.split("=", 1)[1].strip().strip('"').strip("'")
    sys.exit("TRIPO_API_KEY missing")

def req(method, path, body=None, raw=None, ctype=None):
    headers = {"Authorization": "Bearer " + key()}
    data = None
    if body is not None:
        data = json.dumps(body).encode(); headers["Content-Type"] = "application/json"
    if raw is not None:
        data = raw; headers["Content-Type"] = ctype
    r = urllib.request.Request(BASE + path, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(r, timeout=120) as resp:
            return json.loads(resp.read())
    except urllib.error.HTTPError as e:
        sys.exit(f"HTTP {e.code}: {e.read().decode()[:500]}")

def balance():
    return req("GET", "/account/balance")["data"]

def upload(path):
    b = uuid.uuid4().hex
    p = pathlib.Path(path)
    ct = mimetypes.guess_type(p.name)[0] or "image/png"
    body = (f"--{b}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"{p.name}\"\r\n"
            f"Content-Type: {ct}\r\n\r\n").encode() + p.read_bytes() + f"\r\n--{b}--\r\n".encode()
    return req("POST", "/files", raw=body, ctype=f"multipart/form-data; boundary={b}")["data"]["file_token"]

def create(endpoint, payload):
    return req("POST", endpoint, body=payload)["data"]["task_id"]

def wait(task_id, out_dir, name):
    while True:
        d = req("GET", f"/tasks/{task_id}")["data"]
        st = d.get("status")
        print(f"{name}: {st} {d.get('progress')}", flush=True)
        if st == "success":
            break
        if st in ("failed", "cancelled", "banned", "expired", "unknown"):
            sys.exit(f"{name} ended: {json.dumps(d)[:800]}")
        time.sleep(10)
    out = pathlib.Path(out_dir); out.mkdir(parents=True, exist_ok=True)
    o = d["output"]
    pathlib.Path(out, name + ".task.json").write_text(json.dumps(d, indent=2))
    for k, ext in (("model_url", ".glb"), ("rendered_image_url", ".webp")):
        if o.get(k):
            urllib.request.urlretrieve(o[k], out / (name + ext))
    print("saved", out / (name + ".glb"))
    return d
