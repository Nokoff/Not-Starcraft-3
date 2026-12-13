"""Copy a Blender export (Tools/bl_export.py output) into the Unity project with Unity-ready textures.
Usage: python install_model.py <export_dir> <Name> <unity_dir> [max_size]
Writes <Name>.fbx, _BaseColor, _Normal, _MetallicSmoothness (R=metal, A=1-roughness), _Occlusion PNGs."""
import sys, shutil, pathlib
from PIL import Image, ImageChops

src, name, dst = pathlib.Path(sys.argv[1]), sys.argv[2], pathlib.Path(sys.argv[3])
max_size = int(sys.argv[4]) if len(sys.argv) > 4 else 4096
dst.mkdir(parents=True, exist_ok=True)

def fit(im):
    if max(im.size) > max_size:
        im = im.resize((max_size, max_size), Image.LANCZOS)
    return im

shutil.copy(src / f"{name}.fbx", dst / f"{name}.fbx")
fit(Image.open(src / f"{name}_Color.png").convert("RGB")).save(dst / f"{name}_BaseColor.png")
fit(Image.open(src / f"{name}_NormalGL.png").convert("RGB")).save(dst / f"{name}_Normal.png")
o, r, m = fit(Image.open(src / f"{name}_ORM.png").convert("RGB")).split()
Image.merge("RGBA", (m, m, m, ImageChops.invert(r))).save(dst / f"{name}_MetallicSmoothness.png")
o.save(dst / f"{name}_Occlusion.png")
print("installed", dst)
