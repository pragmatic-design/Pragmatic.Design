"""The reference cases of generic and refinement regions, the combination operators, and the page and file forms, built
from segments.py; make-references.py adds them to its own and checks each with jbig2dec and PDFBox."""

import pathlib
import struct

import numpy as np
from PIL import Image, ImageDraw

from segments import (AND, END_OF_STRIPE, IMMEDIATE_GENERIC, IMMEDIATE_LOSSLESS_GENERIC, IMMEDIATE_REFINEMENT,
                      INTERMEDIATE_GENERIC, OR, REPLACE, UNKNOWN, XNOR, XOR, Segment, embedded, file_of, generic_data,
                      mmr_data, page_segments, refinement_data)
from symbol_cases import glyphs

REPO = pathlib.Path('/repo')
PHOTOGRAPHS = REPO / 'Pragmatic.Imaging/tests/Pragmatic.Imaging.Tests/References/Photographs'
CCITT = REPO / 'Pragmatic.Imaging/tests/Pragmatic.Imaging.Codecs.Tests/References/Ccitt'


# The images.
def coffee():
    with Image.open(PHOTOGRAPHS / 'coffee.png') as photo:
        grey = np.asarray(photo.convert('L'))[120:271, 200:403]
    return (grey <= 110).astype(np.uint8)


def shapes(width=320, height=200, variant=0):
    image = Image.new('1', (width, height), 0)
    draw = ImageDraw.Draw(image)
    rng = np.random.default_rng(993 + variant)
    for _ in range(18):
        x, y = int(rng.integers(0, width - 40)), int(rng.integers(0, height - 30))
        w, h = int(rng.integers(6, 40)), int(rng.integers(4, 30))
        (draw.ellipse if rng.integers(0, 2) else draw.rectangle)((x, y, x + w, y + h), fill=1)
    for _ in range(6):
        draw.line([tuple(int(v) for v in rng.integers(0, (width, height))) for _ in range(2)], fill=1, width=int(rng.integers(1, 4)))
    draw.rectangle((10, height - 40, width - 10, height - 32), fill=1)
    return np.asarray(image, dtype=np.uint8)


def noisy(width=160, height=120):
    """Noise at half density, every third row the one above it and every seventh blank: typical and not, in turn."""
    rows = np.random.default_rng(1993).integers(0, 2, (height, width), dtype=np.uint8)
    for y in range(height):
        if y % 7 == 3:
            rows[y] = 0
        elif y % 3 == 2:
            rows[y] = rows[y - 1]
    return rows


def changed(bits, seed):
    """bits with a few strokes drawn and erased: what a refinement codes against the original."""
    image = Image.fromarray(bits * 255).convert('1')
    draw = ImageDraw.Draw(image)
    rng = np.random.default_rng(seed)
    height, width = bits.shape
    for i in range(10):
        x, y = int(rng.integers(0, width - 20)), int(rng.integers(0, height - 12))
        draw.rectangle((x, y, x + int(rng.integers(2, 20)), y + int(rng.integers(1, 12))), fill=i % 2)
    return (np.asarray(image) > 0).astype(np.uint8)


def ccitt_g4():
    fax = (CCITT / 'coffee-g4-203x151.fax').read_bytes()
    bits = np.unpackbits(np.frombuffer((CCITT / 'coffee-g4-203x151.bits').read_bytes(), np.uint8).reshape(151, -1), axis=1)
    return fax, bits[:, :203]


def combine(page, bits, x, y, op):
    h, w = bits.shape
    area = page[y:y + h, x:x + w]
    region = bits[:area.shape[0], :area.shape[1]]
    page[y:y + h, x:x + w] = {OR: area | region, AND: area & region, XOR: area ^ region,
                              XNOR: 1 - (area ^ region), REPLACE: region}[op]


def text_page():
    """Lines of generated glyphs, each repeated, apart from one another: what jbig2enc's symbol mode finds symbols in."""
    letters = glyphs(14, 2026, [9, 12, 7, 10])
    rng = np.random.default_rng(1230)
    page = np.zeros((160, 400), np.uint8)
    for line in range(6):
        x = 6
        while x < 380:
            glyph = letters[int(rng.integers(0, len(letters)))]
            h, w = glyph.shape
            page[8 + 25 * line + 12 - h:8 + 25 * line + 12, x:x + w] = glyph
            x += w + int(rng.integers(2, 9))
    return page


def cases():
    """Each case: name, bytes, whether embedded (no file header), the page expected, and what it holds."""
    picture = coffee()
    drawing = shapes()
    out = []

    def page(width, height, segments, expected, what, **flags):
        return embedded(page_segments(width, height, segments, **flags)), True, expected, what

    h, w = drawing.shape
    for template, at, tpgdon, what in (
            (0, [(5, -2), (-6, -1), (1, -3), (-3, -2)], True, 'template 0 with its four adaptive pixels moved, typical prediction'),
            (1, [(-4, 0)], True, 'template 1, the adaptive pixel on the current row, typical prediction'),
            (2, [(2, -1)], False, 'template 2'),
            (3, [(-5, -1)], True, 'template 3 with its adaptive pixel moved, typical prediction')):
        segments = [Segment(1, IMMEDIATE_LOSSLESS_GENERIC, generic_data(drawing, template=template, at=at, tpgdon=tpgdon))]
        out.append((f'generic-template{template}', *page(w, h, segments, drawing, f'a {w} x {h} drawing, {what}')))

    # Typical prediction codes its SLTP bit in a fixed context, which a drawing's regular neighbourhoods may never reach:
    # then any context number decodes alike, and the file proves nothing about it. Noise reaches every context, so a
    # decoder that puts SLTP in the wrong one, or orders the template's pixels otherwise, goes wrong on these.
    noise = noisy()
    nh, nw = noise.shape
    for template in range(4):
        segments = [Segment(1, IMMEDIATE_LOSSLESS_GENERIC, generic_data(noise, template=template, tpgdon=True))]
        out.append((f'generic-noise-template{template}', *page(nw, nh, segments, noise,
                                                               f'{nw} x {nh} pixels of noise, rows repeated and blank, '
                                                               f'template {template} with typical prediction')))

    fax, faxbits = ccitt_g4()
    segments = [Segment(1, IMMEDIATE_LOSSLESS_GENERIC, mmr_data(fax, 203, 151))]
    out.append(('generic-mmr', *page(203, 151, segments, faxbits,
                                      'the thresholded coffee crop, MMR: the Group 4 strip of Ccitt/coffee-g4-203x151.fax')))

    for name, template, tpgron, (x, y, rw, rh) in (
            ('refine-page-template0', 0, False, (0, 0, w, h)), ('refine-page-template1', 1, False, (0, 0, w, h)),
            ('refine-page-template0-tpgr', 0, True, (0, 0, w, h)), ('refine-page-template1-tpgr', 1, True, (0, 0, w, h)),
            ('refine-page-offset', 0, False, (40, 30, 200, 120))):
        after = changed(drawing, 40 + template)
        reference = drawing[y:y + rh, x:x + rw]
        expected = drawing.copy()
        expected[y:y + rh, x:x + rw] = after[y:y + rh, x:x + rw]
        segments = [Segment(1, IMMEDIATE_LOSSLESS_GENERIC, generic_data(drawing)),
                    Segment(2, IMMEDIATE_REFINEMENT, refinement_data(after[y:y + rh, x:x + rw], reference, x, y, REPLACE, template, tpgron))]
        label = 'with' if tpgron else 'without'
        where = 'the whole page' if (rw, rh) == (w, h) else f'the {rw} x {rh} area at ({x}, {y})'
        out.append((name, *page(w, h, segments, expected, f'the drawing, then {where} refined against the page, '
                                                         f'template {template} {label} typical prediction', refinements=True)))

    part = picture[20:100, 30:150]
    after = changed(part, 7)
    expected = np.zeros((120, 180), np.uint8)
    combine(expected, after, 40, 25, OR)
    segments = [Segment(1, INTERMEDIATE_GENERIC, generic_data(part)),
                Segment(2, IMMEDIATE_REFINEMENT, refinement_data(after, part, 40, 25, OR, 0, False, at=((-2, -1), (1, -2))), referred=(1,))]
    out.append(('refine-intermediate', *page(180, 120, segments, expected,
                                              'a part of the coffee crop as an intermediate region, refined and placed on the page, '
                                              'adaptive pixels moved', refinements=True)))

    expected = np.zeros((130, 220), np.uint8)
    segments = []
    for number, (x, y, op) in enumerate(((0, 0, OR), (70, 30, XOR), (20, 55, AND), (110, 10, XNOR), (150, 75, REPLACE)), start=1):
        bits = picture[number * 10:number * 10 + 70, number * 15:number * 15 + 90]
        combine(expected, bits, x, y, op)
        segments.append(Segment(number, IMMEDIATE_LOSSLESS_GENERIC, generic_data(bits, x=x, y=y, op=op)))
    out.append(('combination-operators', *page(220, 130, segments, expected,
                                                'parts of the coffee crop placed with OR, XOR, AND, XNOR and REPLACE, overlapping, one '
                                                'past the right and bottom edges')))

    expected = np.ones((151, 203), np.uint8)
    part = picture[:100, :150]
    combine(expected, part, 30, 40, AND)
    segments = [Segment(1, IMMEDIATE_LOSSLESS_GENERIC, generic_data(part, x=30, y=40, op=AND))]
    out.append(('page-default-black', *page(203, 151, segments, expected,
                                             'a page whose default pixel is black, a part of the coffee crop ANDed on it', default_black=True)))

    top, middle, bottom = picture[:64], picture[64:114], picture[114:]
    segments = [Segment(1, IMMEDIATE_LOSSLESS_GENERIC, generic_data(top, template=1)),
                Segment(2, END_OF_STRIPE, struct.pack('>I', 63)),
                Segment(3, IMMEDIATE_GENERIC, generic_data(middle, y=64, template=2, tpgdon=True, unknown_rows=True), length=UNKNOWN),
                Segment(4, END_OF_STRIPE, struct.pack('>I', 113)),
                Segment(5, IMMEDIATE_LOSSLESS_GENERIC, generic_data(bottom, y=114, template=3)),
                Segment(6, END_OF_STRIPE, struct.pack('>I', 150))]
    out.append(('striped-unknown-height', *page(203, UNKNOWN, segments, picture,
                                                 'the thresholded coffee crop on a striped page of unknown height, three stripes, the '
                                                 'second a region of unknown length and height', stripe=64)))

    segments = page_segments(203, 151, [Segment(1, IMMEDIATE_LOSSLESS_GENERIC, generic_data(picture, template=3))])
    what = 'the thresholded coffee crop, template 3'
    out.append(('file-sequential', file_of(segments), False, picture, what + ', a file in sequential organisation'))
    out.append(('file-random-access', file_of(segments, sequential=False), False, picture, what + ', a file in random-access organisation'))
    return out
