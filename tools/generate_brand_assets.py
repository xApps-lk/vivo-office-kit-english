import os
import argparse
from PIL import Image, ImageDraw, ImageFont, ImageFilter

def load_font(names, size):
    for nm in names:
        fp = os.path.join(r"C:\Windows\Fonts", nm)
        if os.path.exists(fp):
            return ImageFont.truetype(fp, size)
    return ImageFont.load_default()

def main():
    repo_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    parser = argparse.ArgumentParser(description="Generate X APPs icons & GitHub hero banner.")
    parser.add_argument("--logo", required=True, help="Path to source 1024x1024 X APPs logo image")
    parser.add_argument("--out", default=os.path.join(repo_root, "assets"), help="Output assets directory")
    args = parser.parse_args()

    os.makedirs(args.out, exist_ok=True)
    im = Image.open(args.logo).convert("RGBA")
    w, h = im.size
    px = im.load()

    min_x, min_y, max_x, max_y = w, h, 0, 0
    for y in range(h):
        for x in range(w):
            r, g, b, _ = px[x, y]
            if r > 22 or g > 22 or b > 22:
                if x < min_x: min_x = x
                if y < min_y: min_y = y
                if x > max_x: max_x = x
                if y > max_y: max_y = y

    cx = (min_x + max_x) // 2
    cy = (min_y + max_y) // 2
    span = max(max_x - min_x, max_y - min_y)
    half = int(span * 1.34) // 2
    crop_box = (max(0, cx - half), max(0, cy - half), min(w, cx + half), min(h, cy + half))

    # 4x supersampling (2048 -> 512) for anti-aliased squircle borders
    SS = 2048
    cropped_ss = im.crop(crop_box).resize((SS, SS), Image.Resampling.LANCZOS)
    mask_ss = Image.new("L", (SS, SS), 0)
    ImageDraw.Draw(mask_ss).rounded_rectangle((32, 32, SS - 33, SS - 33), radius=432, fill=255)

    icon_ss = Image.new("RGBA", (SS, SS), (0, 0, 0, 0))
    bg_ss = Image.new("RGBA", (SS, SS), (8, 8, 10, 255))
    bg_ss.paste(cropped_ss, (0, 0))
    icon_ss.paste(bg_ss, (0, 0), mask_ss)

    rim_ss = ImageDraw.Draw(icon_ss)
    rim_ss.rounded_rectangle((32, 32, SS - 33, SS - 33), radius=432, outline=(46, 48, 58, 255), width=20)
    rim_ss.rounded_rectangle((48, 48, SS - 49, SS - 49), radius=416, outline=(225, 29, 42, 180), width=8)

    icon_512 = icon_ss.resize((512, 512), Image.Resampling.LANCZOS)
    icon_512.save(os.path.join(args.out, "xapps-logo.png"), "PNG")
    icon_512.save(
        os.path.join(args.out, "xapps.ico"),
        format="ICO",
        sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)],
    )

    banner = Image.new("RGBA", (1280, 640), (7, 7, 10, 255))
    glow = Image.new("RGBA", (1280, 640), (0, 0, 0, 0))
    g_draw = ImageDraw.Draw(glow)
    g_draw.ellipse((80, 100, 560, 540), fill=(220, 24, 38, 70))
    g_draw.ellipse((820, -80, 1340, 420), fill=(220, 24, 38, 38))
    banner = Image.alpha_composite(banner, glow.filter(ImageFilter.GaussianBlur(80)))

    logo_hero = icon_ss.resize((300, 300), Image.Resampling.LANCZOS)
    banner.paste(logo_hero, (110, 170), logo_hero)
    b_draw = ImageDraw.Draw(banner)

    f_badge = load_font(["segoeuib.ttf", "arialbd.ttf"], 19)
    f_title = load_font(["segoeuib.ttf", "arialbd.ttf"], 54)
    f_sub = load_font(["segoeui.ttf", "arial.ttf"], 25)
    f_pill = load_font(["segoeuib.ttf", "arialbd.ttf"], 18)

    b_draw.rounded_rectangle((460, 168, 760, 208), radius=20, fill=(38, 10, 15, 255), outline=(228, 32, 45, 255), width=2)
    b_draw.text((484, 175), "X APPs  •  OFFICIAL RELEASE", font=f_badge, fill=(255, 255, 255, 255))
    b_draw.text((460, 226), "vivo Office Kit", font=f_title, fill=(255, 255, 255, 255))
    b_draw.text((460, 292), "100% English Edition", font=f_title, fill=(235, 36, 48, 255))
    b_draw.text((460, 374), "Complete UI, Notes AI, Remote PC, Timezones & Error Localization", font=f_sub, fill=(200, 205, 216, 255))
    b_draw.text((460, 412), "Preserves Full OriginOS / CN vivo Cloud Connectivity", font=f_sub, fill=(148, 154, 170, 255))

    px_off = 460
    for pl in ["1-Click Setup .EXE", "OriginOS Sync Intact", "Backup & Restore", "by X APPs"]:
        tw = int(b_draw.textlength(pl, font=f_pill))
        pw = tw + 34
        b_draw.rounded_rectangle((px_off, 474, px_off + pw, 514), radius=10, fill=(20, 21, 28, 255), outline=(62, 65, 80, 255), width=1)
        b_draw.text((px_off + 17, 482), pl, font=f_pill, fill=(236, 238, 245, 255))
        px_off += pw + 14

    banner.convert("RGB").save(os.path.join(args.out, "github-banner.png"), "PNG", optimize=True)
    print("Generated X APPs brand assets in:", args.out)

if __name__ == "__main__":
    main()
