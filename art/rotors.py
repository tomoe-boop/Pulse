"""Run blender -b -t 2 -P art/render.py -- --rotors, then python art/rotors.py."""
from pathlib import Path
from PIL import Image
root=Path(__file__).resolve().parents[1]
for model,asset in [('gpu','rotors'),('trio','trioFans'),('halo','haloFans')]:
    sheet=Image.new("RGBA",(330*12,240))
    for i in range(12):
        with Image.open(root/f'artifacts/rotors/{model}/{i}.png') as frame:
            assert frame.size==(330,240)
            sheet.paste(frame,(330*i,0))
    sheet.save(root/f'ui/{asset}.webp',quality=90,method=6)
