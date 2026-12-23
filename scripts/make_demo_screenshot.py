#!/usr/bin/env python3
"""Render docs/demo-screenshots/cli-output.png from captured terminal output."""
from PIL import Image, ImageDraw, ImageFont

text = open("/tmp/demo_out.txt").read().rstrip("\n")
lines = text.split("\n")

F = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf", 18)
FB = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSansMono-Bold.ttf", 18)

pad = 28
line_h = 30
width = 1000
height = pad * 2 + 44 + line_h * (len(lines) + 1)

img = Image.new("RGB", (width, height), (30, 33, 40))
d = ImageDraw.Draw(img)

# title bar
d.rectangle([0, 0, width, 40], fill=(44, 48, 58))
for i, c in enumerate([(255, 95, 86), (255, 189, 46), (39, 201, 63)]):
    d.ellipse([16 + i * 26, 13, 30 + i * 26, 27], fill=c)
d.text((110, 11), "bytex-algoguard — terminal", font=FB, fill=(160, 168, 182))

y = 40 + pad
for line in lines:
    if line.startswith("$"):
        d.text((pad, y), line, font=FB, fill=(126, 211, 160))
    elif line.startswith("RISK BREACH") or line.startswith("Halted=True"):
        d.text((pad, y), line, font=F, fill=(255, 120, 120))
    elif "Slippage" in line or "FILL" in line:
        d.text((pad, y), line, font=F, fill=(120, 190, 255))
    else:
        d.text((pad, y), line, font=F, fill=(224, 228, 236))
    y += line_h

img.save("/home/boxd/bytex-algoguard/docs/demo-screenshots/cli-output.png")
print("wrote docs/demo-screenshots/cli-output.png")
