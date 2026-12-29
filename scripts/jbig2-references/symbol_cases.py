"""The reference cases of symbol dictionaries, text regions, pattern dictionaries and halftone regions, coded by the
script's own coders (dictionaries.py); make-references.py adds them to its own and checks each with jbig2dec and PDFBox."""

import numpy as np
from PIL import Image, ImageDraw

from dictionaries import Aggregate, Generic, Refined, dictionary, halftone, pattern_dictionary, text_region
from symbols import BOTTOMLEFT, BOTTOMRIGHT, TOPLEFT, TOPRIGHT, Text, compose, table_segment

SYMBOL_DICTIONARY, IMMEDIATE_TEXT, PATTERN_DICTIONARY, IMMEDIATE_HALFTONE, TABLES = 0, 6, 16, 22, 53
OR, AND, XOR, XNOR, REPLACE = range(5)


def glyphs(count, seed, heights):
    """count glyph-like bitmaps, each a few strokes and blobs, of the heights given in turn."""
    rng = np.random.default_rng(seed)
    out = []
    for i in range(count):
        h, w = heights[i % len(heights)], int(rng.integers(4, 15))
        image = Image.new('1', (w, h), 0)
        draw = ImageDraw.Draw(image)
        for _ in range(3):
            x0, y0 = int(rng.integers(0, w)), int(rng.integers(0, h))
            x1, y1 = int(rng.integers(x0, w)), int(rng.integers(y0, h))
            [draw.rectangle, draw.ellipse, draw.line][int(rng.integers(0, 3))]((x0, y0, x1, y1), fill=1)
        out.append(np.asarray(image, dtype=np.uint8))
    return out


def classes_of(symbols):
    """Height classes as T.88 codes them: heights increasing, each class's widths not decreasing."""
    heights = sorted({s.shape[0] for s in symbols})
    return [[Generic(s) for s in sorted((s for s in symbols if s.shape[0] == h), key=lambda s: s.shape[1])] for h in heights]


def touched(bits, seed, rdw=0, rdh=0):
    """bits grown by rdw x rdh and a few pixels changed: what a refined instance or symbol codes."""
    rng = np.random.default_rng(seed)
    h, w = bits.shape
    out = np.zeros((h + rdh, w + rdw), np.uint8)
    out[:min(h, h + rdh), :min(w, w + rdw)] = bits[:h + rdh, :w + rdw]
    for _ in range(4):
        out[int(rng.integers(0, out.shape[0])), int(rng.integers(0, out.shape[1]))] ^= 1
    return out


def layout(rng, symbols, lines, per_line, line_height, log_strips=0, refine=None, ids=None):
    """Strips of instances: each line a strip, the first S of a line back at the left, gaps of -1 to 3 pixels."""
    ids = ids or list(range(len(symbols)))
    strips, firsts, n = [], 0, 1 << log_strips
    for line in range(lines):
        instances = []
        for k in range(per_line):
            inst = {'id': ids[int(rng.integers(0, len(ids)))]}
            if k == 0:
                inst['dfs'] = 2 + 3 * line - firsts
                firsts = 2 + 3 * line
            else:
                inst['ids'] = int(rng.integers(-1, 4))
            if log_strips:
                inst['curt'] = int(rng.integers(0, n))
            if refine and refine(line, k):
                rdw, rdh, rdx, rdy = (int(v) for v in rng.integers(-1, 2, 4))
                inst['refine'] = (rdw, rdh, rdx, rdy, touched(symbols[inst['id']], line * 31 + k, rdw, rdh))
            instances.append(inst)
        strips.append((line_height // n if line else 1, instances))
    return strips


def symbol_cases(Segment, page):
    """Each case as make-references.py's cases() gives them: name, bytes, whether embedded, page expected, what."""
    out = []
    rng = np.random.default_rng(9930)
    letters = glyphs(12, 993, [9, 12, 7])

    # A dictionary and a text region, arithmetic coded throughout.
    data, symbols, _ = dictionary(classes_of(letters), [], [0, 12])
    text = Text(220, 70, 1, layout(rng, symbols, 4, 14, 16))
    region, expected = text_region(text, symbols, 0, 0, OR)
    segments = [Segment(1, SYMBOL_DICTIONARY, data), Segment(2, IMMEDIATE_TEXT, region, referred=(1,))]
    out.append(('symbols-text', *page(220, 70, segments, expected, 'twelve generated glyphs in three height classes, '
                                                                    'then a text region of four lines of them, arithmetic coded')))

    # The text region's placement: each corner, transposed or not, strips of two and four rows, S offsets, operators.
    expected = np.zeros((260, 300), np.uint8)
    segments = [Segment(1, SYMBOL_DICTIONARY, data)]
    variants = ((BOTTOMLEFT, False, 1, 3, XOR, 0), (TOPRIGHT, False, 2, -2, OR, 0), (BOTTOMRIGHT, False, 0, 0, OR, 1),
                (TOPLEFT, True, 1, 1, OR, 0), (BOTTOMLEFT, True, 0, -1, XOR, 0), (TOPRIGHT, True, 2, 0, AND, 1),
                (BOTTOMRIGHT, True, 1, 2, XNOR, 0))
    for number, (corner, transposed, log_strips, ds_offset, op, default) in enumerate(variants, start=2):
        x, y = (number - 2) % 4 * 75, (number - 2) // 4 * 130
        text = Text(70, 120, 1, layout(rng, symbols, 3, 5, 16, log_strips), corner=corner, transposed=transposed, op=op,
                    default=default, ds_offset=ds_offset, log_strips=log_strips)
        region, bits = text_region(text, symbols, x, y, OR)
        compose(expected, bits, x, y, OR)
        segments.append(Segment(number, IMMEDIATE_TEXT, region, referred=(1,)))
    out.append(('symbols-text-placement', *page(300, 260, segments, expected,
                                                'the glyphs placed by seven text regions: each reference corner, transposed '
                                                'and not, strips of one, two and four rows, S offsets, the default pixel black, '
                                                'and the operators within a region')))

    # Refined instances, of changed size, in a text region.
    text = Text(220, 70, 1, layout(rng, symbols, 4, 12, 16, refine=lambda line, k: (line + k) % 3 == 0), refine=True,
                rtemplate=0, rat=((-2, -1), (1, 1)))
    region, expected = text_region(text, symbols, 0, 0, OR)
    segments = [Segment(1, SYMBOL_DICTIONARY, data), Segment(2, IMMEDIATE_TEXT, region, referred=(1,))]
    out.append(('symbols-text-refine', *page(220, 70, segments, expected, 'a text region whose every third instance is '
                                                                          'refined, grown or shrunk by a pixel, template 0 '
                                                                          'with its adaptive pixels moved')))

    # A dictionary of refinements and aggregates of another dictionary's symbols; it exports only some.
    base, base_symbols, _ = dictionary(classes_of(letters[:6]), [], [0, 6], template=1)

    def refining(rtemplate, rat, singles=True, grow=1):
        """Two refined symbols of the base's lowest class, then two aggregates, the second refining the first new symbol,
        grown by grow pixels; an aggregate is a text region that refines (Table 17), with the dictionary's refinement
        template. Without singles, the aggregates alone, the second refining a symbol of the base."""
        first = Refined(0, 0, 0, touched(base_symbols[0], 3))
        second = Refined(1, 1, -1, touched(base_symbols[1], 4))
        word = Text(40, 14, 1, [(1, [{'id': 0, 'dfs': 0}, {'id': 3, 'ids': 1}, {'id': 5, 'ids': 0}])], refine=True,
                    rtemplate=rtemplate, rat=rat)
        target = 6 if singles else 2
        refined = touched(first.bits if singles else base_symbols[2], 5, grow, 0)
        pair = Text(30, 16, 1, [(1, [{'id': 1, 'dfs': 1}, {'id': target, 'ids': 2, 'refine': (grow, 0, 0, 0, refined)}])],
                    refine=True, rtemplate=rtemplate, rat=rat)
        return ([[first, second]] if singles else []) + [[Aggregate(word)], [Aggregate(pair)]]

    rat = ((-2, -1), (1, -2))
    for name, rtemplate, singles, exports, what in (
            ('symbols-aggregate', 1, True, [2, 2, 2, 4], 'refines and aggregates the symbols of another, refinement '
                                                         'template 1, exporting some'),
            ('symbols-aggregate-template0', 0, False, [0, 8], 'aggregates the symbols of another, refinement template 0 '
                                                               'with its adaptive pixels moved')):
        agg, agg_symbols, _ = dictionary(refining(rtemplate, rat, singles), base_symbols, exports, refagg=True,
                                         rtemplate=rtemplate, rat=rat)
        referred = base_symbols + agg_symbols
        text = Text(200, 50, 1, layout(rng, referred, 2, 12, 20))
        region, expected = text_region(text, referred, 0, 0, OR)
        segments = [Segment(1, SYMBOL_DICTIONARY, base), Segment(2, SYMBOL_DICTIONARY, agg, referred=(1,)),
                    Segment(3, IMMEDIATE_TEXT, region, referred=(1, 2))]
        out.append((name, *page(200, 50, segments, expected, f'a dictionary that {what}, and a text region drawing on both')))

    # Huffman coded: a dictionary whose widths use a table segment, a text region whose first S does too.
    table, custom = table_segment([(2, 3), (2, 4), (3, 4)], 0, 40, 3, 3, 4, 4, 3)
    # Four prefix bits, so the lines end inside a byte: jbig2dec 0.20 refuses a table whose last line ends on a byte
    # boundary ("segment too short", jbig2_huffman.c tests boffset + HTPS >= the bits there are).
    fs_table, fs_custom = table_segment([(2, 5), (2, 6), (2, 7)], -32, 160, 4, 3, 3, 3, None)
    data, symbols, _ = dictionary(classes_of(letters), [], [0, 12], huffman=True, dw_table=(custom, 0))
    text = Text(220, 70, 1, layout(rng, symbols, 4, 14, 16, ids=[0, 2, 3, 5, 7, 8, 11]))
    region, expected = text_region(text, symbols, 0, 0, OR, huffman=True, fs_table=fs_custom)
    segments = [Segment(1, TABLES, table), Segment(2, TABLES, fs_table), Segment(3, SYMBOL_DICTIONARY, data, referred=(1,)),
                Segment(4, IMMEDIATE_TEXT, region, referred=(2, 3))]
    out.append(('symbols-huffman', *page(220, 70, segments, expected,
                                         'the glyphs Huffman coded, an uncompressed collective bitmap per height class, the '
                                         'widths in a table segment; a Huffman-coded text region of some of them, its '
                                         'symbol code table run-length coded, its first S in a second table segment')))

    # Huffman coded with refinement, the refined bitmap arithmetic coded: a dictionary that aggregates, read by an
    # arithmetic-coded text region; and a Huffman-coded text region with a refined instance. Each has one refinement:
    # PDFBox starts an arithmetic decoder at the first refined bitmap and goes on with it at the next
    # (TextRegion.decodeIb creates it only while it is null), where each refined bitmap is its own BMSIZE bytes, so a
    # second one is decoded by neither reference. Within the aggregate the refinement's sizes and offsets are 0: Table
    # 17 codes them with B.15, which jbig2dec follows and PDFBox reads as B.14 (TextRegion.getTable(14 + 0)), and 0 is
    # the one value the two tables code alike.
    agg, agg_symbols, _ = dictionary(refining(1, rat, singles=False, grow=0), base_symbols, [0, 8], refagg=True,
                                     rtemplate=1, huffman=True)
    referred = base_symbols + agg_symbols
    text = Text(200, 50, 1, layout(rng, referred, 2, 12, 20))
    region, expected = text_region(text, referred, 0, 0, OR)
    segments = [Segment(1, SYMBOL_DICTIONARY, base), Segment(2, SYMBOL_DICTIONARY, agg, referred=(1,)),
                Segment(3, IMMEDIATE_TEXT, region, referred=(1, 2))]
    out.append(('symbols-huffman-aggregate', *page(200, 50, segments, expected,
                                                   'a Huffman-coded dictionary that aggregates another\'s symbols, refining one '
                                                   'of them, and a text region drawing on both')))

    text = Text(200, 50, 1, layout(rng, base_symbols, 2, 10, 20, refine=lambda line, k: line == 1 and k == 3), refine=True,
                rtemplate=1)
    region, expected = text_region(text, base_symbols, 0, 0, OR, huffman=True)
    segments = [Segment(1, SYMBOL_DICTIONARY, base), Segment(2, IMMEDIATE_TEXT, region, referred=(1,))]
    out.append(('symbols-huffman-refine', *page(200, 50, segments, expected,
                                                'a Huffman-coded text region with a refined instance, grown or shrunk by a '
                                                'pixel')))

    # Retained contexts: a second dictionary coded from where the first left its bitmap contexts.
    first, first_symbols, state = dictionary(classes_of(letters[:6]), [], [0, 6], retain=True)
    second, second_symbols, _ = dictionary(classes_of(letters[6:]), first_symbols, [6, 6], use=state)
    referred = first_symbols + second_symbols
    text = Text(220, 50, 1, layout(rng, referred, 2, 14, 20))
    region, expected = text_region(text, referred, 0, 0, OR)
    segments = [Segment(1, SYMBOL_DICTIONARY, first), Segment(2, SYMBOL_DICTIONARY, second, referred=(1,)),
                Segment(3, IMMEDIATE_TEXT, region, referred=(1, 2))]
    out.append(('symbols-retained-contexts', *page(220, 50, segments, expected,
                                                   'two dictionaries, the second coded in the bitmap contexts the first '
                                                   'retained, and a text region of both')))

    # Halftones: a ramp of patterns on a square grid, and on a turned grid that starts outside the region, skipping.
    ramp = []
    for level in range(9):
        cell = np.zeros(16, np.uint8)
        cell[[0, 10, 2, 8, 5, 15, 7, 13, 4][:level]] = 1
        ramp.append(cell.reshape(4, 4))
    yy, xx = np.mgrid[0:30, 0:40]
    values = ((xx + yy) * 9 // 70).clip(0, 8)
    region, expected = halftone(160, 120, 0, 0, OR, ramp, values, (0, 0), (4 << 8, 0))
    segments = [Segment(1, PATTERN_DICTIONARY, pattern_dictionary(ramp)), Segment(2, IMMEDIATE_HALFTONE, region, referred=(1,))]
    out.append(('halftone', *page(160, 120, segments, expected, 'nine 4 x 4 patterns of a ramp, a 40 x 30 grid of them '
                                                                 'from a diagonal gradient, template 0')))

    values = (np.random.default_rng(994).integers(0, 9, (36, 44)))
    region, expected = halftone(150, 110, 5, 5, OR, ramp, values, (-40 << 8, -10 << 8), (0x380, 0x100), template=2, skip=True,
                                combine=XOR, default=1)
    expected_page = np.zeros((120, 160), np.uint8)
    compose(expected_page, expected, 5, 5, OR)
    segments = [Segment(1, PATTERN_DICTIONARY, pattern_dictionary(ramp, template=1)),
                Segment(2, IMMEDIATE_HALFTONE, region, referred=(1,))]
    out.append(('halftone-skip', *page(160, 120, segments, expected_page,
                                       'the ramp patterns, template 1, on a turned grid that starts outside the region, its '
                                       'cells outside skipped, gray values at random, template 2, XOR on a black region')))
    return out
