"""Run blender -b -t 2 -P art/render.py -- --rotors, then python art/rotors.py."""
from pathlib import Path
from PIL import Image
import sys
root=Path(__file__).resolve().parents[1]
for model,asset in [('gpu','rotors'),('trio','trioFans'),('halo','haloFans')]:
    if "--trio" in sys.argv and model!="trio":continue
    sheet=Image.new("RGBA",(660*12,480))
    for i in range(12):
        with Image.open(root/f'artifacts/rotors/{model}/{i}.png') as frame:
            assert frame.size==(660,480)
            sheet.paste(frame,(660*i,0))
    sheet.save(root/f'ui/{asset}.webp',quality=95,method=6)
