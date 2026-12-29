"""Generate Pulse's 5x7 temperature digits with fontTools."""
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
font = FontBuilder(1000, isTTF=True)
glyphs = {'.notdef': TTGlyphPen(None).glyph()}
for index, rows in enumerate(digits):
    pen = TTGlyphPen(None)
    for row, bits in enumerate(rows):
        for col in range(5):
            if bits & (16 >> col):
                x, y = 100 * col, 100 * (6-row)
                pen.moveTo((x,y))
                pen.lineTo((x,y+100))
                pen.lineTo((x+100,y+100))
                pen.lineTo((x+100,y))
                pen.closePath()
    glyphs['digit'+str(index)] = pen.glyph()
font.setupGlyphOrder(list(glyphs))
font.setupCharacterMap({48+i:'digit'+str(i) for i in range(10)})
font.setupGlyf(glyphs)
font.setupHorizontalMetrics({name:(600,0) for name in glyphs})
font.setupHorizontalHeader(ascent=850, descent=-150)
font.setupNameTable(dict(familyName='Pulse Pixel', styleName='Regular'))
font.setupOS2(sTypoAscender=850, sTypoDescender=-150, usWinAscent=850, usWinDescent=150)
font.setupPost()
font.save(Path(__file__).resolve().parents[1]/'ui'/'pixel.ttf')
