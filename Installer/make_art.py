# Генерирует иконку и картинки мастера установки из ассетов игры.
from pathlib import Path
from PIL import Image

root = Path(__file__).resolve().parent.parent
out = root / "Installer" / "art"
icon = Image.open(root / "Assets/_Project/UI/Art/Icon.png").convert("RGBA")
icon.save(out / "icon.ico", sizes=[(s, s) for s in (16, 24, 32, 48, 64, 128, 256)])

menu = Image.open(root / "Docs/menu.png").convert("RGB")
h = menu.height
side = menu.crop((0, 0, round(h * 164 / 314), h))  # левая часть меню с неоновым логотипом
bg = (20, 12, 24)
for scale in (100, 150, 200):
    k = scale / 100
    side.resize((round(164 * k), round(314 * k)), Image.LANCZOS).save(out / f"wizard-{scale}.bmp")
    s = round(55 * k)
    small = Image.new("RGB", (s, s), bg)
    small.paste(icon.resize((s, s), Image.LANCZOS), (0, 0), icon.resize((s, s), Image.LANCZOS))
    small.save(out / f"small-{scale}.bmp")
