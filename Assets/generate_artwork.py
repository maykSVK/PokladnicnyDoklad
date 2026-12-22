from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


ROOT = Path(__file__).parent
FONT = Path(r"C:\Windows\Fonts\segoeui.ttf")
FONT_BOLD = Path(r"C:\Windows\Fonts\segoeuib.ttf")
SCALE = 3


def font(size, bold=False):
    return ImageFont.truetype(str(FONT_BOLD if bold else FONT), size * SCALE)


def logo(size):
    image = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    draw.rounded_rectangle((0, 0, size - 1, size - 1), radius=int(size * 0.22), fill="#087F8C")
    points = [
        (0.25, 0.19), (0.75, 0.19), (0.75, 0.77), (0.68, 0.72),
        (0.61, 0.77), (0.54, 0.72), (0.47, 0.77), (0.40, 0.72),
        (0.33, 0.77), (0.25, 0.72)
    ]
    draw.polygon([(int(x * size), int(y * size)) for x, y in points], fill="white")
    width = max(2, int(size * 0.035))
    for y, right in [(0.32, 0.64), (0.41, 0.57)]:
        draw.line((int(size * 0.35), int(size * y), int(size * right), int(size * y)),
                  fill="#087F8C", width=width)
    draw.rounded_rectangle((int(size * 0.35), int(size * 0.50), int(size * 0.45), int(size * 0.63)),
                           radius=width, fill="#36B3AD")
    draw.rounded_rectangle((int(size * 0.49), int(size * 0.46), int(size * 0.59), int(size * 0.63)),
                           radius=width, fill="#36B3AD")
    draw.rounded_rectangle((int(size * 0.63), int(size * 0.40), int(size * 0.70), int(size * 0.63)),
                           radius=width, fill="#087F8C")
    return image


icon = logo(512 * SCALE).resize((512, 512), Image.Resampling.LANCZOS)
icon.save(ROOT / "logo.png")
icon.save(ROOT / "app.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])

width, height = 720 * SCALE, 320 * SCALE
splash = Image.new("RGB", (width, height))
draw = ImageDraw.Draw(splash)
for x in range(width):
    ratio = x / (width - 1)
    color = tuple(int(a + (b - a) * ratio) for a, b in zip((18, 42, 70), (17, 91, 104)))
    draw.line((x, 0, x, height), fill=color)
brand = logo(114 * SCALE)
splash.paste(brand, (48 * SCALE, 52 * SCALE), brand)
draw.text((190 * SCALE, 56 * SCALE), "PREHĽAD PREDAJA", font=font(13, True), fill="#8BE2DC")
draw.text((190 * SCALE, 82 * SCALE), "Pokladničný prehľad", font=font(29, True), fill="white")
draw.text((190 * SCALE, 134 * SCALE), "Fiškálne doklady a platby na jednom mieste",
          font=font(15), fill="#C5E1E5")
draw.line((48 * SCALE, 216 * SCALE, 672 * SCALE, 216 * SCALE), fill="#416D78", width=SCALE)
draw.text((48 * SCALE, 239 * SCALE), "Aplikácia sa spúšťa...", font=font(17), fill="white")
draw.text((48 * SCALE, 270 * SCALE), "Prosím, chvíľu počkajte.", font=font(13), fill="#C5E1E5")
splash.resize((720, 320), Image.Resampling.LANCZOS).save(ROOT / "splash.png")
