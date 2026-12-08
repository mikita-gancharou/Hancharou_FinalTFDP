"""Cover 630x500, banner 960x260 and screenshots for the itch page, from playtest frames."""
import sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageEnhance

full = sys.argv[1]           # folder with the extracted 1920x1080 frames
out = sys.argv[2]            # page folder
font_path = sys.argv[3]      # kenvector_future.ttf
ORANGE = (242, 163, 58)
DARK = (21, 18, 14)

def title(draw, xy, text, size, anchor="mm", fill=ORANGE, stroke=7):
    f = ImageFont.truetype(font_path, size)
    draw.text(xy, text, font=f, fill=fill, anchor=anchor, stroke_width=stroke, stroke_fill=DARK)

# Cover: three cars side by side under the start gantry.
src = Image.open(f"{full}/w_84.2.jpg").convert("RGB")
cover = src.crop((540, 250, 1440, 964)).resize((630, 500), Image.LANCZOS)
cover = ImageEnhance.Contrast(cover).enhance(1.08)
cover = ImageEnhance.Color(cover).enhance(1.15)
shade = Image.new("L", (630, 500), 0)
d = ImageDraw.Draw(shade)
for y in range(0, 190):
    d.line([(0, y), (630, y)], fill=int(170 * (1 - y / 190) ** 1.4))
cover.paste(Image.new("RGB", (630, 500), DARK), (0, 0), shade)
d = ImageDraw.Draw(cover)
title(d, (315, 62), "SCRAPYARD", 64)
title(d, (315, 128), "RALLYCROSS", 56, fill=(255, 236, 200))
cover.save(f"{out}/cover.png")

# Banner: the start straight, dark fade, title.
ban = src.crop((240, 150, 1680, 540)).resize((960, 260), Image.LANCZOS).filter(ImageFilter.GaussianBlur(2))
ban = ImageEnhance.Brightness(ban).enhance(0.55)
d = ImageDraw.Draw(ban)
title(d, (480, 105), "SCRAPYARD RALLYCROSS", 58)
f = ImageFont.truetype(font_path, 20)
d.text((480, 172), "1-2 PLAYERS  /  SPLIT SCREEN", font=f, fill=(230, 220, 200), anchor="mm", stroke_width=3, stroke_fill=DARK)
fade = Image.new("L", (960, 260), 0)
fd = ImageDraw.Draw(fade)
for y in range(200, 260):
    fd.line([(0, y), (960, y)], fill=int(255 * (y - 200) / 60))
ban.paste(Image.new("RGB", (960, 260), DARK), (0, 0), fade)
ban.save(f"{out}/banner.png")

# Screenshots, full size.
for i, name in enumerate(["g_023", "w_84.2", "g_243", "w_80", "x_51", "g_214", "g_196"], 1):
    Image.open(f"{full}/{name}.jpg").convert("RGB").save(f"{out}/shot_{i}.jpg", quality=92)
print("ok")

# Behind itch's "Run game" button: the start, blurred and dimmed.
bg = Image.open(f"{full}/g_023.jpg").convert("RGB").crop((200, 130, 1720, 985)).resize((1280, 720), Image.LANCZOS)
ImageEnhance.Brightness(bg.filter(ImageFilter.GaussianBlur(6))).enhance(0.6).save(f"{out}/embed_bg.jpg", quality=88)
