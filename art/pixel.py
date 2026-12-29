"""Generate Pulse's 5x7 display font with fontTools."""
from pathlib import Path
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen

digits = [
    [14,17,19,21,25,17,14], [4,12,4,4,4,4,14],
    [14,17,1,2,4,8,31], [30,1,1,14,1,1,30],
    [2,6,10,18,31,2,2], [31,16,16,30,1,1,30],
    [14,16,16,30,17,17,14], [31,1,2,4,8,8,8],
    [14,17,17,14,17,17,14], [14,17,17,15,1,1,14]
]
# Each base-32 character encodes one row, leftmost pixel in bit 4.
letters = {
    'A':'ehhvhhh', 'B':'uhhuhhu','C':'eggggge','D':'uhhhhhu','E':'vgguggv',
    'F':'vgguggg','G':'eggnhhe','H':'hhhvhhh','I':'e44444e','J':'72222ic',
    'K':'hikokih','L':'ggggggv','M':'hrllhhh','N':'hpljhhh','O':'ehhhhhe',
    'P':'uhhuggg','Q':'ehhhlid','R':'uhhukih','S':'fgge11u','T':'v444444',
    'U':'hhhhhhe','V':'hhhhha4','W':'hhhllla','X':'hha4ahh','Y':'hha4444','Z':'v1248gv',
    'Б':'vgguhhu','Г':'vgggggg','Д':'6aaaavh','Ё':'a0vgugv','Ж':'hllellh',
    'З':'u11611u','И':'hhhjlph','Й':'a4hjlph','Л':'799999h','П':'vhhhhhh',
    'У':'hhhf11e','Ф':'4ellle4','Ц':'iiiiiv1','Ч':'hhhf111','Ш':'llllllv',
    'Щ':'lllllv1','Ъ':'o88e99e','Ы':'hhhpllp','Ь':'ggguhhu','Э':'u11f11u',
    'Ю':'illtlli','Я':'fhhf59h',
    'a':'00e1fhf','b':'gguhhhu','c':'00fgggf','d':'11fhhhf','e':'00ehvge',
    'f':'344e444','g':'00fhhf1u','h':'gguhhhh','i':'4044444','j':'2022222c',
    'k':'ggikoki','l':'8444442','m':'00qllll','n':'00uhhhh','o':'00ehhhe',
    'p':'00uhhhug','q':'00fhhhf1','r':'00moggg','s':'00fge1u','t':'44e4443',
    'u':'00hhhhf','v':'00hhha4','w':'00hllla','x':'00ha4ah','y':'00hhhf1e','z':'00v248v',
    'б':'7cguhhe','в':'00uiuiu','г':'00vgggg','д':'006aaavh','ё':'a0ehvge',
    'ж':'00hlelh','з':'00u161u','и':'00hjlph','й':'a4hjlph','к':'00ikoki','л':'007999h',
    'м':'00hrlhh','н':'00hhvhh','п':'00vhhhh','т':'00v4444','ф':'04ellle4',
    'ц':'00iiiiv1','ч':'00hhf11','ш':'00llllv','щ':'00llllv1','ъ':'00o8e9e',
    'ы':'00hhplp','ь':'00gguhu','э':'00u1f1u','ю':'00iltli','я':'00fhf9h',
    '%':'ppi48jj','°':'6996000',':':'0040040','-':'000e000','.':'0000004',
    ',':'00000048','>':'0842480','_':'000000v'
}
for char, original in zip('АВЕКМНОРСТХаеорсух', 'ABEKMHOPCTXaeopcyx', strict=True):
    letters[char] = letters[original]
patterns = {str(i): rows for i, rows in enumerate(digits)}
patterns.update({c: [int(row,32) for row in pattern] for c,pattern in letters.items()})
font = FontBuilder(1000, isTTF=True)
glyphs = {'.notdef': TTGlyphPen(None).glyph()}
widths = {'.notdef': (600,0)}
cmap = {}
for char, rows in patterns.items():
    assert 7 <= len(rows) <= 8, char
    name = f'uni{ord(char):04X}'
    cmap[ord(char)] = name
    left = min(i for i in range(5) if any(bits & (16 >> i) for bits in rows)) if not char.isdigit() else 0
    right = max(i for i in range(5) if any(bits & (16 >> i) for bits in rows)) if not char.isdigit() else 4
    widths[name] = (100 * (right-left+2),0)
    pen = TTGlyphPen(None)
    # Trace the outside of each stroke so adjacent pixels have no antialiasing seams.
    edges = set()
    for row, bits in enumerate(rows):
        for col in range(5):
            if bits & (16 >> col):
                x, y = 100 * (col-left), 106 * (6-row)
                corners = [(x,y),(x,y+106),(x+100,y+106),(x+100,y)]
                for a,b in zip(corners,corners[1:]+corners[:1]):
                    if (b,a) in edges:
                        edges.remove((b,a))
                    else:
                        edges.add((a,b))
    while edges:
        start,point = min(edges)
        edges.remove((start,point))
        pen.moveTo(start)
        previous = start
        while point != start:
            # At diagonal corners keep the filled pixels on the right.
            dx,dy = point[0]-previous[0],point[1]-previous[1]
            target = min((b for a,b in edges if a == point),
                         key=lambda b: dx*(b[1]-point[1])-dy*(b[0]-point[0]))
            edges.remove((point,target))
            if dx*(target[1]-point[1]) != dy*(target[0]-point[0]):
                pen.lineTo(point)
            previous,point = point,target
        pen.closePath()
    glyphs[name] = pen.glyph()
font.setupGlyphOrder(list(glyphs))
font.setupCharacterMap(cmap)
font.setupGlyf(glyphs)
font.setupHorizontalMetrics(widths)
font.setupHorizontalHeader(ascent=850, descent=-150)
font.setupNameTable(dict(familyName='Pulse Pixel', styleName='Regular'))
font.setupOS2(sTypoAscender=850, sTypoDescender=-150, usWinAscent=850, usWinDescent=150)
font.setupPost()
font.save(Path(__file__).resolve().parents[1]/'ui'/'pixel.ttf')
