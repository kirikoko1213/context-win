"""Generate src/ContextWin/Assets/app.ico (run with Pillow installed)."""
from pathlib import Path

from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parent.parent / "src" / "ContextWin" / "Assets" / "app.ico"
S = 1024  # draw large, downsample for anti-aliasing


def rounded(draw, box, radius, fill):
    draw.rounded_rectangle(box, radius=radius, fill=fill)


def main():
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    # panel background
    rounded(d, (64, 64, S - 64, S - 64), 190, (30, 32, 36, 255))
    rounded(d, (64, 64, S - 64, S - 64), 190, (44, 48, 54, 255), )
    # inner dark surface
    rounded(d, (104, 104, S - 104, S - 104), 150, (24, 26, 30, 255))
    # three rows; middle one highlighted green
    rows = [
        (230, 300, (104, 108, 116, 255), (118, 122, 130, 255)),
        (420, 490, (76, 170, 82, 255), (255, 255, 255, 235)),
        (610, 680, (104, 108, 116, 255), (118, 122, 130, 255)),
    ]
    for y0, y1, bar, fg in rows:
        rounded(d, (170, y0, S - 170, y1), 26, bar)
        # icon square
        cy = (y0 + y1) // 2
        rounded(d, (215, cy - 40, 295, cy + 40), 16, fg)
        # title bar
        rounded(d, (330, cy - 16, S - 340, cy + 16), 14, fg)
        # short second line for dim rows only
        if bar[0] < 90:
            rounded(d, (330, cy + 32, S - 470, cy + 44), 6, fg)

    # Save multi-size ICO (Pillow handles downsampling)
    img.save(OUT, format="ICO", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    print("wrote", OUT)


if __name__ == "__main__":
    main()
