"""Generate the original illustrated art used by the Exploding Kittens UI.

Requires Pillow. Artwork is drawn locally from antialiased vector-like shapes.
"""
from math import cos, pi, sin
from pathlib import Path
from PIL import Image, ImageDraw
import uuid

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "Assets" / "Resources" / "CatArt"
OUT.mkdir(parents=True, exist_ok=True)
Q, S = 3, 512


def p(v):
    return int(round(v * Q))


def rgb(value, a=255):
    v = value.lstrip("#")
    return tuple(int(v[i:i + 2], 16) for i in (0, 2, 4)) + (a,)


def xy(points):
    return [(p(x), p(y)) for x, y in points]


def canvas(size=S):
    return Image.new("RGBA", (size * Q, size * Q), (0, 0, 0, 0))


def grad(top, bottom):
    im = canvas()
    d = ImageDraw.Draw(im)
    for y in range(im.height):
        t = y / max(1, im.height - 1)
        c = tuple(int(top[i] * (1 - t) + bottom[i] * t) for i in range(3)) + (255,)
        d.line((0, y, im.width, y), fill=c)
    return im


def ellipse(d, box, fill, outline=None, width=1):
    d.ellipse(tuple(p(v) for v in box), fill=fill, outline=outline, width=p(width) if outline else 1)


def rounded(d, box, radius, fill, outline=None, width=1):
    d.rounded_rectangle(tuple(p(v) for v in box), radius=p(radius), fill=fill,
                        outline=outline, width=p(width) if outline else 1)


def polygon(d, pts, fill, outline=None, width=1):
    d.polygon(xy(pts), fill=fill)
    if outline:
        d.line(xy(pts + [pts[0]]), fill=outline, width=p(width), joint="curve")


def line(d, pts, color, width=2):
    d.line(xy(pts), fill=color, width=p(width), joint="curve")


def curve(d, a, b, c, e, color, width=2):
    pts = []
    for i in range(31):
        t, u = i / 30, 1 - i / 30
        pts.append((u**3*a[0] + 3*u*u*t*b[0] + 3*u*t*t*c[0] + t**3*e[0],
                    u**3*a[1] + 3*u*u*t*b[1] + 3*u*t*t*c[1] + t**3*e[1]))
    line(d, pts, color, width)


def star(d, x, y, r, color):
    pts = []
    for i in range(10):
        a = -pi/2 + i*pi/5
        rr = r if i % 2 == 0 else r*.42
        pts.append((x + cos(a)*rr, y + sin(a)*rr))
    polygon(d, pts, color)


OUTLINE = (49, 35, 46, 255)


def cat(d, x=256, y=253, fur=(226, 137, 72, 255), shade=(167, 89, 54, 255),
        eye=(72, 185, 154, 255), collar=(95, 164, 123, 255), style=0):
    # Bust and collar.
    polygon(d, [(x-142,500),(x-130,424),(x-91,377),(x-31,354),(x+31,354),
                (x+91,377),(x+130,424),(x+142,500)], shade, OUTLINE, 7)
    rounded(d, (x-79,392,x+79,464), 30, collar, OUTLINE, 5)
    polygon(d, [(x-26,393),(x,425),(x+26,393),(x+12,380),(x-12,380)], (255,222,135,255), OUTLINE, 3)
    # Ears, inner ears and face.
    polygon(d, [(x-107,y-66),(x-122,y-169),(x-37,y-115)], fur, OUTLINE, 7)
    polygon(d, [(x+107,y-66),(x+122,y-169),(x+37,y-115)], fur, OUTLINE, 7)
    polygon(d, [(x-98,y-95),(x-108,y-147),(x-64,y-119)], (220,126,133,255))
    polygon(d, [(x+98,y-95),(x+108,y-147),(x+64,y-119)], (220,126,133,255))
    ellipse(d, (x-128,y-153,x+128,y+116), fur, OUTLINE, 7)
    ellipse(d, (x-111,y+7,x-28,y+75), shade)
    ellipse(d, (x+28,y+7,x+111,y+75), shade)
    # Big eyes, brows and muzzle.
    ellipse(d,(x-78,y-35,x-29,y+22),eye,OUTLINE,4); ellipse(d,(x+29,y-35,x+78,y+22),eye,OUTLINE,4)
    ellipse(d,(x-58,y-26,x-42,y+14),(37,29,38,255)); ellipse(d,(x+42,y-26,x+58,y+14),(37,29,38,255))
    ellipse(d,(x-60,y-28,x-48,y-16),(255,255,244,255)); ellipse(d,(x+40,y-28,x+52,y-16),(255,255,244,255))
    curve(d,(x-81,y-51),(x-61,y-66),(x-42,y-66),(x-24,y-53),OUTLINE,5)
    curve(d,(x+24,y-53),(x+42,y-66),(x+61,y-66),(x+81,y-51),OUTLINE,5)
    ellipse(d,(x-51,y+26,x+51,y+96),(250,228,204,255),OUTLINE,4)
    polygon(d,[(x-15,y+34),(x+15,y+34),(x,y+51)],(183,91,105,255),OUTLINE,2)
    curve(d,(x,y+50),(x-1,y+66),(x-20,y+72),(x-28,y+62),OUTLINE,3)
    curve(d,(x,y+50),(x+1,y+66),(x+20,y+72),(x+28,y+62),OUTLINE,3)
    for side in (-1,1):
        for off in (-6,18,42):
            curve(d,(x+side*62,y+48+off),(x+side*82,y+39+off),(x+side*99,y+42+off),(x+side*121,y+31+off),OUTLINE,2)
    # Six unique silhouettes/accessories.
    if style == 1:  # ninja bandana
        polygon(d,[(x-124,y-70),(x-110,y-105),(x+108,y-104),(x+124,y-68),(x,y-50)],(188,53,63,255),OUTLINE,5)
        polygon(d,[(x+91,y-91),(x+169,y-113),(x+132,y-64),(x+181,y-52),(x+113,y-42)],(188,53,63,255),OUTLINE,4)
        star(d,x,y-76,13,(255,223,148,255))
    elif style == 2:  # bread beret
        ellipse(d,(x-98,y-173,x+93,y-103),(217,161,96,255),OUTLINE,5)
        for xx,yy in [(x-47,y-142),(x+7,y-158),(x+47,y-134)]: line(d,[(xx-8,yy-8),(xx+8,yy+5)],(255,225,163,255),4)
    elif style == 3:  # space helmet
        ellipse(d,(x-145,y-178,x+145,y+120),None,(117,220,232,220),7)
        line(d,[(x+84,y-148),(x+113,y-193)],(117,220,232,255),6)
        ellipse(d,(x+103,y-205,x+125,y-183),(255,219,111,255),OUTLINE,3)
        star(d,x-94,y-115,9,(255,255,255,235)); star(d,x+91,y-68,9,(255,255,255,235))
    elif style == 4:  # shadow hood
        polygon(d,[(x-139,y-71),(x-134,y-168),(x-85,y-197),(x,y-215),(x+85,y-197),
                  (x+134,y-168),(x+139,y-71),(x+95,y-126),(x+64,y-145),(x,y-155),
                  (x-64,y-145),(x-95,y-126)],(62,47,86,255),OUTLINE,6)
        ellipse(d,(x-122,y-121,x+122,y+112),fur,OUTLINE,5)
        for xx in (x-53,x+53):
            ellipse(d,(xx-22,y-7,xx+22,y+12),(251,213,102,255))
            ellipse(d,(xx-5,y-5,xx+5,y+11),OUTLINE)
    elif style == 5:  # wizard hat
        polygon(d,[(x-111,y-115),(x-47,y-199),(x-77,y-211),(x+23,y-176),(x+100,y-117)],(69,68,126,255),OUTLINE,6)
        ellipse(d,(x-119,y-128,x+119,y-91),(247,193,83,255),OUTLINE,4)
        star(d,x-42,y-156,12,(255,228,141,255)); star(d,x+43,y-127,8,(255,228,141,255))
    else:  # ginger tabby marks
        for side in (-1,1):
            for j in range(3):
                xx=x+side*(97-j*10)
                line(d,[(xx,y-5+j*13),(xx+side*10,y+8+j*13)],OUTLINE,4)
        star(d,x+94,y-102,10,(255,229,126,255))


def portrait(name, top, bottom, accent, fur, shade, eye, collar, style):
    im=grad(rgb(top)[:3],rgb(bottom)[:3]); d=ImageDraw.Draw(im)
    ellipse(d,(44,44,468,468),(255,255,255,13),(*rgb(accent)[:3],105),2)
    ellipse(d,(62,62,450,450),None,(*rgb(accent)[:3],55),1)
    for x,y,r in [(73,116,7),(427,120,5),(93,369,5),(411,350,7),(162,70,4),(358,78,4)]: star(d,x,y,r,(*rgb(accent)[:3],215))
    cat(d,fur=rgb(fur),shade=rgb(shade),eye=rgb(eye),collar=rgb(collar),style=style)
    curve(d,(54,420),(104,463),(150,468),(186,449),(255,218,154,115),2)
    curve(d,(458,420),(408,463),(362,468),(326,449),(255,218,154,115),2)
    save(im,name)


def scene(top,bottom,accent):
    im=grad(top,bottom); d=ImageDraw.Draw(im)
    ellipse(d,(44,28,468,452),(255,255,255,11),(*accent,65),2)
    ellipse(d,(76,60,436,420),None,(255,255,255,28),1)
    for x,y,r in [(77,94,8),(427,99,7),(87,381,6),(425,373,8),(160,72,4),(352,81,4)]: star(d,x,y,r,(*accent,205))
    return im


def floating_card(im,d,x,y,w=76,h=108,color=(252,232,189,255),angle=0):
    card=Image.new("RGBA",(p(w),p(h)),(0,0,0,0)); cd=ImageDraw.Draw(card)
    cd.rounded_rectangle((p(1),p(1),p(w-1),p(h-1)),radius=p(9),fill=color,outline=(79,48,44,255),width=p(3))
    cd.rounded_rectangle((p(6),p(6),p(w-6),p(h-6)),radius=p(6),outline=(220,173,93,255),width=p(1))
    cx,cy=p(w/2),p(h/2)
    cd.ellipse((cx-p(16),cy-p(10),cx-p(2),cy+p(10)),fill=(232,148,69,255))
    cd.ellipse((cx+p(2),cy-p(10),cx+p(16),cy+p(10)),fill=(232,148,69,255))
    cd.ellipse((cx-p(11),cy-p(8),cx-p(7),cy+p(8)),fill=(47,35,41,255))
    cd.ellipse((cx+p(7),cy-p(8),cx+p(11),cy+p(8)),fill=(47,35,41,255))
    card=card.rotate(angle,resample=Image.Resampling.BICUBIC,expand=True)
    im.alpha_composite(card,(p(x)-card.width//2,p(y)-card.height//2))


def save(im,name):
    im.resize((im.width//Q,im.height//Q),Image.Resampling.LANCZOS).save(OUT/f"{name}.png",optimize=True)


def attack():
    im=scene((83,39,55),(32,28,50),(255,114,97)); d=ImageDraw.Draw(im)
    for pts in [[(62,175),(123,157),(106,181),(156,170)],[(448,171),(391,154),(410,180),(362,170)],[(64,300),(128,285),(114,311),(165,297)]]:
        line(d,pts,(255,188,119,200),5)
    star(d,256,203,145,(203,70,75,100))
    cat(d,fur=(241,154,72,255),shade=(183,93,51,255),eye=(255,215,109,255),collar=(189,58,68,255))
    ellipse(d,(311,269,443,398),(248,193,131,255),OUTLINE,7)
    for a in range(8):
        z=a*pi/4; line(d,[(377+cos(z)*70,333+sin(z)*70),(377+cos(z)*94,333+sin(z)*94)],(255,193,111,230),5)
    save(im,"card_attack")


def skip():
    im=scene((41,78,111),(23,36,70),(117,218,226)); d=ImageDraw.Draw(im)
    ellipse(d,(59,72,453,442),None,(89,207,216,82),5); ellipse(d,(83,100,429,415),None,(89,207,216,82),5)
    cat(d,fur=(211,203,183,255),shade=(150,145,140,255),eye=(106,211,221,255),collar=(65,151,190,255),style=3)
    ellipse(d,(64,238,190,371),(68,174,205,90),(166,245,237,230),5)
    curve(d,(77,311),(124,237),(151,264),(177,300),(195,249,225,220),8)
    for x,y in [(101,180),(414,187),(386,359)]: star(d,x,y,17,(237,250,212,255))
    save(im,"card_skip")


def shuffle():
    im=scene((43,99,91),(24,45,67),(138,228,178)); d=ImageDraw.Draw(im)
    for x,y,a,c in [(112,178,-24,(252,209,118,255)),(388,143,20,(220,136,157,255)),(401,328,-19,(135,201,229,255)),(115,351,18,(237,173,112,255))]:
        floating_card(im,d,x,y,67,94,c,a)
    curve(d,(101,231),(177,78),(330,84),(419,245),(199,252,201,155),4)
    curve(d,(411,265),(353,414),(186,429),(99,293),(199,252,201,155),4)
    cat(d,x=256,y=265,fur=(245,219,177,255),shade=(192,157,120,255),eye=(113,190,151,255),collar=(79,158,121,255),style=2)
    save(im,"card_shuffle")


def future():
    im=scene((78,57,126),(31,34,80),(205,161,255)); d=ImageDraw.Draw(im)
    for x,y in [(102,124),(407,109),(88,302),(425,309),(156,81),(345,72)]: star(d,x,y,11,(232,214,255,230))
    cat(d,x=256,y=234,fur=(213,208,221,255),shade=(144,143,177,255),eye=(167,213,206,255),collar=(124,90,173,255),style=5)
    for r,a in [(112,25),(90,36),(69,45)]: ellipse(d,(256-r,354-r,256+r,354+r),(164,136,255,a))
    ellipse(d,(172,270,340,434),(92,112,183,210),(226,207,255,245),5)
    ellipse(d,(188,286,324,418),(174,207,251,190),(255,255,255,180),2)
    star(d,231,334,17,(255,249,203,255))
    floating_card(im,d,155,386,43,61,(248,220,163,255),-14); floating_card(im,d,361,388,43,61,(178,208,231,255),14)
    save(im,"card_see_future")


def favor():
    im=scene((132,79,57),(60,39,52),(255,203,126)); d=ImageDraw.Draw(im)
    cat(d,x=174,y=235,fur=(239,161,80,255),shade=(177,92,54,255),eye=(83,173,147,255),collar=(101,164,116,255))
    cat(d,x=340,y=237,fur=(201,203,210,255),shade=(131,143,156,255),eye=(107,177,200,255),collar=(124,91,161,255),style=4)
    ellipse(d,(205,298,312,349),(247,190,102,255),OUTLINE,5)
    polygon(d,[(207,324),(176,298),(178,350)],(225,132,89,255),OUTLINE,4)
    ellipse(d,(285,313,297,325),(42,37,45,255)); line(d,[(238,310),(255,340)],(211,127,69,255),3)
    star(d,138,347,13,(255,223,156,235)); star(d,372,347,13,(255,223,156,235))
    save(im,"card_favor")


def swap():
    im=scene((74,107,78),(30,50,56),(198,224,138)); d=ImageDraw.Draw(im)
    cat(d,x=172,y=248,fur=(230,169,102,255),shade=(162,111,74,255),eye=(83,182,154,255),collar=(139,171,95,255))
    cat(d,x=342,y=249,fur=(203,205,217,255),shade=(130,138,165,255),eye=(112,193,192,255),collar=(102,143,125,255),style=1)
    curve(d,(193,297),(222,240),(290,240),(322,298),(255,220,123,220),8)
    floating_card(im,d,256,296,61,86,(255,224,163,255),-6)
    line(d,[(223,377),(256,402),(289,377)],(243,206,125,210),4)
    save(im,"card_swap_paws")


def exploding():
    im=scene((137,52,56),(59,25,51),(255,182,93)); d=ImageDraw.Draw(im)
    star(d,256,226,179,(255,124,82,125)); star(d,256,226,136,(251,185,96,165))
    polygon(d,[(100,382),(148,292),(178,329),(208,237),(249,313),(275,218),(319,320),(355,274),(407,387)],(242,91,59,255),OUTLINE,7)
    cat(d,x=256,y=261,fur=(248,202,121,255),shade=(212,135,74,255),eye=(70,132,179,255),collar=(215,93,78,255))
    for pts in [[(104,170),(140,183)],[(390,159),(422,135)],[(97,271),(129,261)],[(400,269),(431,281)]]:
        line(d,pts,(255,233,163,245),5)
    ellipse(d,(231,307,281,369),(71,43,48,255))
    save(im,"card_exploding_cat")


def defuse():
    im=scene((47,96,99),(25,43,69),(127,231,202)); d=ImageDraw.Draw(im)
    cat(d,x=256,y=236,fur=(224,225,214,255),shade=(156,171,168,255),eye=(91,195,182,255),collar=(62,152,143,255),style=3)
    ellipse(d,(185,304,327,430),(52,61,79,255),(33,32,45,255),7)
    rounded(d,(224,284,288,322),10,(178,157,119,255),(48,39,44,255),4)
    curve(d,(253,289),(251,259),(284,257),(287,235),(245,179,107,255),8)
    star(d,297,222,23,(255,218,111,255))
    polygon(d,[(150,332),(182,319),(185,376),(167,398),(150,376)],(89,200,177,130),(191,251,220,240),4)
    star(d,130,283,11,(205,255,229,240)); star(d,378,350,13,(205,255,229,240))
    save(im,"card_defuse")


def card_back():
    w,h=480,720
    im=Image.new("RGBA",(w*Q,h*Q),(0,0,0,0)); d=ImageDraw.Draw(im)
    d.rounded_rectangle((p(5),p(5),p(w-5),p(h-5)),radius=p(38),fill=(45,28,45,255),outline=(240,192,116,255),width=p(8))
    d.rounded_rectangle((p(22),p(22),p(w-22),p(h-22)),radius=p(27),outline=(221,151,91,255),width=p(2))
    for y in range(95,650,86):
        for x in (61,419):
            color=(230,177,124,78)
            ellipse(d,(x-14,y-9,x+14,y+13),color)
            for dx,dy in [(-14,-15),(0,-21),(14,-15)]: ellipse(d,(x+dx-5,y+dy-5,x+dx+5,y+dy+5),color)
    ellipse(d,(86,161,394,469),(89,48,57,255),(247,197,118,255),6)
    ellipse(d,(107,182,373,448),None,(236,174,119,180),2)
    for a in range(12):
        t=2*pi*a/12; star(d,240+cos(t)*155,315+sin(t)*155,9,(255,216,141,220))
    cat(d,x=240,y=316,fur=(244,157,72,255),shade=(177,88,53,255),eye=(119,205,155,255),collar=(188,70,75,255))
    for yy in (78,635):
        for i in range(7):
            xx=143+i*32; line(d,[(xx,yy-22),(xx+18,yy),(xx,yy+22)],(242,192,126,74),2)
    im.resize((w,h),Image.Resampling.LANCZOS).save(OUT/"card_back.png",optimize=True)


def table():
    w,h=1600,900
    im=Image.new("RGB",(w*Q,h*Q)); d=ImageDraw.Draw(im)
    for y in range(im.height):
        t=y/(im.height-1); c=(int(18+4*t),int(26+8*t),int(31+8*t))
        d.line((0,y,im.width,y),fill=c)
    d.rounded_rectangle((p(88),p(64),p(1512),p(836)),radius=p(92),fill=(16,21,27),outline=(111,72,54),width=p(4))
    d.rounded_rectangle((p(102),p(78),p(1498),p(822)),radius=p(84),fill=(43,91,74),outline=(222,173,106),width=p(3))
    d.rounded_rectangle((p(119),p(95),p(1481),p(805)),radius=p(72),outline=(197,157,102),width=p(2))
    for y in range(112,792,5):
        alpha=8 if y%10==0 else 5
        d.line((p(138),p(y),p(1462),p(y)),fill=(126,194,147,alpha),width=p(1))
    d.ellipse((p(534),p(235),p(1066),p(767)),outline=(225,195,133,25),width=p(3))
    d.ellipse((p(563),p(264),p(1037),p(738)),outline=(225,195,133,17),width=p(2))
    for x,y in [(166,143),(1434,143),(166,757),(1434,757)]:
        color=(222,182,123,125)
        d.ellipse((p(x-23),p(y-15),p(x+23),p(y+20)),fill=color)
        for dx,dy in [(-24,-24),(0,-34),(24,-24)]: d.ellipse((p(x+dx-9),p(y+dy-9),p(x+dx+9),p(y+dy+9)),fill=color)
    for x in range(240,1370,44):
        d.ellipse((p(x),p(101),p(x+3),p(104)),fill=(242,206,143,100))
        d.ellipse((p(x),p(796),p(x+3),p(799)),fill=(242,206,143,100))
    im.resize((w,h),Image.Resampling.LANCZOS).save(OUT/"table_background.png",optimize=True)


def mic_icon(enabled):
    im=canvas(); d=ImageDraw.Draw(im)
    color=(255,208,125,255) if enabled else (208,199,210,255)
    outline=(47,35,46,255)
    rounded(d,(205,117,307,303),48,color,outline,11)
    line(d,[(226,152),(226,254)],(255,246,220,220),6)
    # Cradle and stem.
    d.arc((p(157),p(200),p(355),p(361)),start=0,end=180,fill=outline,width=p(11))
    line(d,[(256,357),(256,403)],outline,11)
    line(d,[(214,407),(298,407)],outline,11)
    line(d,[(226,405),(286,405)],color,5)
    if not enabled:
        line(d,[(150,142),(365,366)],(214,66,73,255),20)
        line(d,[(151,139),(364,362)],(255,206,171,255),5)
    save(im,"ui_mic_on" if enabled else "ui_mic_off")


def chat_badge():
    im=canvas(); d=ImageDraw.Draw(im)
    # A speech balloon shaped like a cat head.
    polygon(d,[(117,144),(151,74),(202,111),(256,93),(310,111),(361,74),(395,144),
               (406,232),(376,291),(319,325),(294,360),(258,337),(207,332),(153,306),(116,253)],
            (247,214,163,255),(63,43,47,255),8)
    ellipse(d,(183,188,216,224),(54,43,48,255)); ellipse(d,(296,188,329,224),(54,43,48,255))
    ellipse(d,(192,193,202,203),(255,255,245,255)); ellipse(d,(305,193,315,203),(255,255,245,255))
    polygon(d,[(238,234),(274,234),(256,251)],(191,86,94,255),(63,43,47,255),3)
    curve(d,(256,250),(254,270),(234,276),(225,267),(63,43,47,255),4)
    curve(d,(256,250),(258,270),(278,276),(287,267),(63,43,47,255),4)
    for x in (110,402):
        star(d,x,365,20,(255,197,113,255))
    save(im,"ui_chat_badge")


def importer_meta(path):
    guid=uuid.uuid5(uuid.NAMESPACE_URL,f"tiktik://{path.relative_to(ROOT).as_posix()}").hex
    lines=[
        "fileFormatVersion: 2",f"guid: {guid}","TextureImporter:","  internalIDToNameTable: []",
        "  externalObjects: {}","  serializedVersion: 13","  mipmaps:","    mipMapMode: 0","    enableMipMap: 0",
        "    sRGBTexture: 1","    linearTexture: 0","  isReadable: 0","  streamingMipmaps: 0","  textureFormat: 1",
        "  maxTextureSize: 2048","  textureSettings:","    serializedVersion: 2","    filterMode: 1","    aniso: 1",
        "    mipBias: 0","    wrapU: 1","    wrapV: 1","    wrapW: 1","  nPOTScale: 0","  compressionQuality: 50",
        "  spriteMode: 1","  spriteExtrude: 1","  spriteMeshType: 1","  alignment: 0","  spritePivot: {x: 0.5, y: 0.5}",
        "  spritePixelsToUnits: 100","  spriteBorder: {x: 0, y: 0, z: 0, w: 0}","  alphaUsage: 1",
        "  alphaIsTransparency: 1","  textureType: 8","  textureShape: 1","  flipbookRows: 1","  flipbookColumns: 1",
        "  platformSettings:","  - serializedVersion: 3","    buildTarget: DefaultTexturePlatform","    maxTextureSize: 2048",
        "    resizeAlgorithm: 0","    textureFormat: -1","    textureCompression: 0","    compressionQuality: 50",
        "    crunchedCompression: 0","    allowsAlphaSplitting: 0","    overridden: 0","    ignorePlatformSupport: 0",
        "  spriteSheet:","    serializedVersion: 2","    sprites: []","    outline: []","    physicsShape: []",
        "    bones: []","    spriteID: "+guid[:32],"    internalID: 0","    vertices: []","    indices:","    edges: []",
        "    weights: []","    secondaryTextures: []","  nameFileIdTable: {}","  assetBundleName:","  assetBundleVariant:",""
    ]
    path.with_suffix(path.suffix+".meta").write_text("\n".join(lines),encoding="utf-8")


def folder_meta(path):
    if path.with_suffix(".meta").exists():
        return
    guid=uuid.uuid5(uuid.NAMESPACE_URL,f"tiktik://{path.relative_to(ROOT).as_posix()}").hex
    path.with_suffix(".meta").write_text(
        f"fileFormatVersion: 2\nguid: {guid}\nfolderAsset: yes\nDefaultImporter:\n"
        "  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
        encoding="utf-8")


def main():
    data=[
        ("portrait_cam_muu_meo","#593B39","#241D2D","#FFB24F","#EF9E4E","#BB5E30","#37CC9A","#63B585",0),
        ("portrait_muop_ninja","#282B45","#141923","#6FE4D8","#303145","#1F2233","#6FE4D8","#B83744",1),
        ("portrait_banh_mi","#705137","#332537","#EBBF6B","#F7D69F","#C59056","#EBBF6B","#A76944",2),
        ("portrait_phihanhgia","#254A64","#142E4B","#6FDEE5","#F0EDE0","#BDC2BD","#6FDEE5","#4AA7C0",3),
        ("portrait_bong_dem","#393252","#19182B","#FFD662","#524967","#2F2B41","#FFD662","#7A4CAE",4),
        ("portrait_phu_thuy","#394064","#1C2039","#A6DEAB","#CBCDD3","#8793A9","#A6DEAB","#545E9C",5),
    ]
    for item in data:
        name,top,bottom,accent,fur,shade,eye,collar,style=item
        portrait(name,top,bottom,accent,fur,shade,eye,collar,int(style))
    attack(); skip(); shuffle(); future(); favor(); swap(); exploding(); defuse(); card_back(); table()
    mic_icon(True); mic_icon(False); chat_badge()
    for path in OUT.glob("*.png"): importer_meta(path)
    folder_meta(ROOT / "Assets" / "Resources")
    folder_meta(OUT)
    print(f"Created {len(list(OUT.glob('*.png')))} illustrated assets in {OUT}")


if __name__=="__main__":
    main()
