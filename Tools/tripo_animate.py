"""Rig Tripo models and retarget preset animations. Costs credits: rig 25, each animation 10.
Usage: python Tools/tripo_animate.py out_dir name[:anim,anim,...] ...
Task ids come from Tools/tripo_tasks.json. Never prints the API key."""
import json, sys, pathlib, time, urllib.request
sys.path.insert(0, str(pathlib.Path(__file__).parent))
import tripo_client as t

RIG_MODEL = "v3.0-20260909"
DEFAULT_ANIMS = ["preset:idle", "preset:walk", "preset:shoot"]

def run(endpoint, payload, out_dir, name):
    tid = t.create(endpoint, payload)
    while True:
        d = t.req("GET", f"/tasks/{tid}")["data"]
        st = d.get("status")
        if st == "success": break
        if st in ("failed", "cancelled", "banned", "expired", "unknown"):
            sys.exit(f"{name}: {st} {json.dumps(d)[:600]}")
        print(f"{name}: {st} {d.get('progress')}", flush=True)
        time.sleep(6)
    out = pathlib.Path(out_dir); out.mkdir(parents=True, exist_ok=True)
    (out / f"{name}.task.json").write_text(json.dumps(d, indent=2))
    url = d["output"].get("model_url")
    if url: urllib.request.urlretrieve(url, out / f"{name}.glb")
    print(f"{name}: done, credits {d.get('credits_consumed')}", flush=True)
    return d

def main():
    out_dir = sys.argv[1]
    ids = json.loads((pathlib.Path(__file__).parent / "tripo_tasks.json").read_text())
    print("balance before", t.balance()["balance_amount"])
    for arg in sys.argv[2:]:
        name, _, anims = arg.partition(":")
        anims = [a if a.startswith("preset:") else "preset:" + a for a in anims.split(",")] if anims else DEFAULT_ANIMS
        rig = run("/animations/rig", {"input": ids[name], "model": RIG_MODEL, "rig_type": "biped", "out_format": "glb"}, out_dir, name + "_rig")
        run("/animations/retarget", {"input": rig["task_id"], "animations": anims, "out_format": "glb",
                                     "animate_in_place": True}, out_dir, name + "_anim")
    print("balance after", t.balance()["balance_amount"])

if __name__ == "__main__":
    main()
