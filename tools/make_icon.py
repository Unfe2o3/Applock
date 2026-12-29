"""Generate the AppLock icon (multi-resolution .ico) with Pillow."""
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
SIZE = 1024


def lerp(a, b, t):
    return int(round(a + (b - a) * t))


def make_master():
    img = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))

    # Diagonal indigo gradient, clipped to a rounded square.
    gradient = Image.new("RGBA", (SIZE, SIZE))
    px = gradient.load()
    start = (49, 46, 129)
    end = (67, 56, 202)
    for y in range(SIZE):
        for x in range(SIZE):
            t = max(0.0, min(1.0, (x * 0.55 + y * 0.45) / SIZE))
            px[x, y] = (
                lerp(start[0], end[0], t),
                lerp(start[1], end[1], t),
                lerp(start[2], end[2], t),
                255,
            )

    mask = Image.new("L", (SIZE, SIZE), 0)
    mask_draw = ImageDraw.Draw(mask)
    margin = 14
    mask_draw.rounded_rectangle(
        [margin, margin, SIZE - margin, SIZE - margin],
        radius=232,
        fill=255,
    )
    img.paste(gradient, (0, 0), mask)

    overlay = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    d = ImageDraw.Draw(overlay)

    # Soft light blob for depth.
    d.ellipse([560, -260, 1240, 420], fill=(255, 255, 255, 20))
    d.ellipse([-160, 640, 400, 1200], fill=(96, 165, 250, 26))

    lock = (255, 255, 255, 255)
    # Shackle arc + legs.
    d.arc([190, 252, 834, 812], start=180, end=360, fill=lock, width=104)
    d.rounded_rectangle([190, 470, 294, 610], radius=52, fill=lock)
    d.rounded_rectangle([730, 470, 834, 610], radius=52, fill=lock)

    # Lock body.
    d.rounded_rectangle([238, 520, 786, 866], radius=92, fill=lock)

    # Keyhole. Use a dark indigo that matches the icon family.
    d.ellipse([456, 600, 568, 712], fill=(49, 46, 129, 255))
    d.rounded_rectangle([484, 656, 540, 776], radius=27, fill=(49, 46, 129, 255))

    img = Image.alpha_composite(img, overlay)

    # Subtle inner rim.
    rim = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    rd = ImageDraw.Draw(rim)
    rd.rounded_rectangle(
        [margin + 10, margin + 10, SIZE - margin - 10, SIZE - margin - 10],
        radius=222,
        outline=(255, 255, 255, 38),
        width=10,
    )
    return Image.alpha_composite(img, rim)


def main():
    master = make_master().resize((512, 512), Image.Resampling.LANCZOS)
    resources = ROOT / "resources"
    docs = ROOT / "docs"
    resources.mkdir(exist_ok=True)
    docs.mkdir(exist_ok=True)
    master.save(resources / "app-512.png")
    master.save(docs / "icon.png")
    master.save(
        resources / "app.ico",
        format="ICO",
        sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)],
    )
    print("Wrote", resources / "app.ico")


if __name__ == "__main__":
    main()
