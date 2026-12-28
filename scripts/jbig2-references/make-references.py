"""The JBIG2 references of Pragmatic.Imaging.Codecs.Tests (References/Jbig2): JBIG2 streams, and jbig2dec's decode of
each as a PBM. Runs in the image the Dockerfile beside it builds:

    docker build -t pragmatic-jbig2-references scripts/jbig2-references
    docker run --rm -v <repository>:/repo pragmatic-jbig2-references

The streams come from two coders. jbig2enc writes what it writes (a generic region, template 0, with and without
typical prediction, as a file and as PDF's embedded stream). The coder in this script writes what jbig2enc does not:
generic templates 1 to 3 and moved adaptive pixels, MMR, refinement regions (both templates, typical prediction, the page
and an intermediate region as the reference), the combination operators, a striped page of unknown height with a region
of unknown length, a page whose default pixel is black, and a file in random-access organisation.

A reference is never produced by the code it checks: each PBM is jbig2dec's output, and the script stops unless it is
also the image that was coded, so a stream this coder got wrong never becomes a reference. Apache PDFBox's decoder reads
every stream too, and the manifest says where it agrees. Three cases are the exception, where jbig2dec 0.20 departs from
T.88 (JBIG2DEC_DIFFERS): their PBM is the image coded, the script requires PDFBox to decode them to it and jbig2dec
still to decode them otherwise."""

import datetime
import json
import pathlib
import struct
import subprocess
import tempfile

import numpy as np
from PIL import Image, ImageDraw

REPO = pathlib.Path('/repo')
PHOTOGRAPHS = REPO / 'Pragmatic.Imaging/tests/Pragmatic.Imaging.Tests/References/Photographs'
CCITT = REPO / 'Pragmatic.Imaging/tests/Pragmatic.Imaging.Codecs.Tests/References/Ccitt'
OUT = REPO / 'Pragmatic.Imaging/tests/Pragmatic.Imaging.Codecs.Tests/References/Jbig2'
TODAY = datetime.date.today().isoformat()

# T.88 Table E.1.
QE = [0x5601, 0x3401, 0x1801, 0x0AC1, 0x0521, 0x0221, 0x5601, 0x5401, 0x4801, 0x3801, 0x3001, 0x2401, 0x1C01, 0x1601,
      0x5601, 0x5401, 0x5101, 0x4801, 0x3801, 0x3401, 0x3001, 0x2801, 0x2401, 0x2201, 0x1C01, 0x1801, 0x1601, 0x1401,
      0x1201, 0x1101, 0x0AC1, 0x09C1, 0x08A1, 0x0521, 0x0441, 0x02A1, 0x0221, 0x0141, 0x0111, 0x0085, 0x0049, 0x0025,
      0x0015, 0x0009, 0x0005, 0x0001, 0x5601]
NMPS = [1, 2, 3, 4, 5, 38, 7, 8, 9, 10, 11, 12, 13, 29, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30,
        31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 45, 46]
NLPS = [1, 6, 9, 12, 29, 33, 6, 14, 14, 14, 17, 18, 20, 21, 14, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 23, 24, 25, 26,
        27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 46]
SWITCH = [1, 0, 0, 0, 0, 0, 1] + [0] * 7 + [1] + [0] * 32


class MqEncoder:
    """The MQ encoder of T.88 Annex E (software convention): ENCODE, RENORME, BYTEOUT and FLUSH, which ends the data
    with 0xFFAC."""

    def __init__(self):
        self.a, self.c, self.ct = 0x8000, 0, 12
        self.buf = bytearray([0])  # the byte before the start, which BYTEOUT reads as B

    def encode(self, contexts, cx, d):
        state, mps = contexts[cx] >> 1, contexts[cx] & 1
        qe = QE[state]
        self.a -= qe
        if d == mps:
            if self.a & 0x8000:
                self.c += qe
                return
            if self.a < qe:
                self.a = qe
            else:
                self.c += qe
            state = NMPS[state]
        else:
            if self.a < qe:
                self.c += qe
            else:
                self.a = qe
            if SWITCH[state]:
                mps = 1 - mps
            state = NLPS[state]
        contexts[cx] = (state << 1) | mps
        while True:
            self.a <<= 1
            self.c <<= 1
            self.ct -= 1
            if self.ct == 0:
                self.byte_out()
            if self.a & 0x8000:
                break

    def byte_out(self):
        if self.buf[-1] == 0xFF:
            self.buf.append(self.c >> 20)
            self.c &= 0xFFFFF
            self.ct = 7
        elif self.c < 0x8000000:
            self.buf.append((self.c >> 19) & 0xFF)
            self.c &= 0x7FFFF
            self.ct = 8
        else:
            self.buf[-1] += 1
            if self.buf[-1] == 0xFF:
                self.c &= 0x7FFFFFF
                self.buf.append(self.c >> 20)
                self.c &= 0xFFFFF
                self.ct = 7
            else:
                self.buf.append((self.c >> 19) & 0xFF)
                self.c &= 0x7FFFF
                self.ct = 8

    def flush(self):
        temp = self.c + self.a
        self.c |= 0xFFFF
        if self.c >= temp:
            self.c -= 0x8000
        self.c <<= self.ct
        self.byte_out()
        self.c <<= self.ct
        self.byte_out()
        if self.buf[-1] != 0xFF:
            self.buf.append(0xFF)
        self.buf.append(0xAC)
        if self.buf[0] != 0:
            raise SystemExit('the MQ encoder carried into the byte before its data')
        return bytes(self.buf[1:])


# The pixels of each generic template, bit 0 first (T.88 6.2.5.3, in the order jbig2dec builds the context), with
# 'A1'..'A4' for the adaptive pixels; and the context typical prediction codes SLTP in (6.2.5.7).
GENERIC = {
    0: [(-1, 0), (-2, 0), (-3, 0), (-4, 0), 'A1', (2, -1), (1, -1), (0, -1), (-1, -1), (-2, -1), 'A2', 'A3', (1, -2), (0, -2),
        (-1, -2), 'A4'],
    1: [(-1, 0), (-2, 0), (-3, 0), 'A1', (2, -1), (1, -1), (0, -1), (-1, -1), (-2, -1), (2, -2), (1, -2), (0, -2), (-1, -2)],
    2: [(-1, 0), (-2, 0), 'A1', (1, -1), (0, -1), (-1, -1), (-2, -1), (1, -2), (0, -2), (-1, -2)],
    3: [(-1, 0), (-2, 0), (-3, 0), (-4, 0), 'A1', (1, -1), (0, -1), (-1, -1), (-2, -1), (-3, -1)],
}
GENERIC_SLTP = {0: 0x9B25, 1: 0x0795, 2: 0x00E5, 3: 0x0195}
GENERIC_AT = {0: [(3, -1), (-3, -1), (2, -2), (-2, -2)], 1: [(3, -1)], 2: [(2, -1)], 3: [(2, -1)]}

# The refinement templates (6.3.5.3): pixels of the region being decoded, then of the reference, bit 0 first, with
# 'A1' and 'A2' for the adaptive pixels; and the SLTP context (6.3.5.6).
REFINEMENT = {
    0: ([(-1, 0), (1, -1), (0, -1), 'A1'], [(1, 1), (0, 1), (-1, 1), (1, 0), (0, 0), (-1, 0), (1, -1), (0, -1), 'A2']),
    1: ([(-1, 0), (1, -1), (0, -1), (-1, -1)], [(1, 1), (0, 1), (1, 0), (0, 0), (-1, 0), (0, -1)]),
}
REFINEMENT_SLTP = {0: 0x100, 1: 0x080}
PAD = 8


def padded(bits):
    out = np.zeros((bits.shape[0] + 2 * PAD, bits.shape[1] + 2 * PAD), dtype=np.uint8)
    out[PAD:-PAD, PAD:-PAD] = bits
    return out


def offsets(template, at):
    return [at[int(p[1]) - 1] if isinstance(p, str) else p for p in template]


def encode_generic(bits, template, at, tpgdon):
    """Generic region decoding procedure (T.88 6.2.5) run backwards: the coded data of bits, 1 for black."""
    height, width = bits.shape
    image = padded(bits)
    pixels = offsets(GENERIC[template], at)
    contexts = bytearray(1 << 16)
    coder = MqEncoder()
    ltp = 0
    for y in range(height):
        if tpgdon:
            typical = int(np.array_equal(bits[y], bits[y - 1]) if y > 0 else not bits[0].any())
            coder.encode(contexts, GENERIC_SLTP[template], typical ^ ltp)
            ltp = typical
            if ltp:
                continue
        py = y + PAD
        for x in range(width):
            px = x + PAD
            cx = 0
            for bit, (dx, dy) in enumerate(pixels):
                cx |= int(image[py + dy, px + dx]) << bit
            coder.encode(contexts, cx, int(bits[y, x]))
    return coder.flush()


def encode_refinement(bits, reference, template, at, tpgron):
    """Generic refinement region decoding procedure (6.3.5) run backwards, the reference at the same place (GRREFERENCEDX
    and GRREFERENCEDY 0), as a refinement region segment has it."""
    height, width = bits.shape
    image, ref = padded(bits), padded(reference)
    current, of_reference = REFINEMENT[template]
    current = offsets(current, at)
    of_reference = offsets(of_reference, at)
    contexts = bytearray(1 << 13)
    coder = MqEncoder()
    ltp = 0

    def context(px, py):
        cx = 0
        for bit, (dx, dy) in enumerate(current):
            cx |= int(image[py + dy, px + dx]) << bit
        for bit, (dx, dy) in enumerate(of_reference, start=len(current)):
            cx |= int(ref[py + dy, px + dx]) << bit
        return cx

    for y in range(height):
        py = y + PAD
        if tpgron:
            uniform = []
            for x in range(width):
                around = ref[py - 1:py + 2, x + PAD - 1:x + PAD + 2]
                uniform.append(int(around[0, 0]) if around.min() == around.max() else None)
            typical = int(all(u is None or u == bits[y, x] for x, u in enumerate(uniform)))
            coder.encode(contexts, REFINEMENT_SLTP[template], typical ^ ltp)
            ltp = typical
        for x in range(width):
            if tpgron and ltp and uniform[x] is not None:
                continue
            coder.encode(contexts, context(x + PAD, py), int(bits[y, x]))
    return coder.flush()


# Segments (7.2) and their data (7.4).
PAGE_INFO, END_OF_PAGE, END_OF_STRIPE, END_OF_FILE = 48, 49, 50, 51
INTERMEDIATE_GENERIC, IMMEDIATE_GENERIC, IMMEDIATE_LOSSLESS_GENERIC = 36, 38, 39
IMMEDIATE_REFINEMENT = 42
OR, AND, XOR, XNOR, REPLACE = range(5)
UNKNOWN = 0xFFFFFFFF


class Segment:
    def __init__(self, number, kind, data, referred=(), length=None):
        self.number, self.kind, self.data, self.referred = number, kind, data, referred
        self.length = len(data) if length is None else length

    def header(self):
        size = 1 if self.number <= 256 else 2 if self.number <= 65536 else 4
        out = struct.pack('>IB', self.number, self.kind)
        out += bytes([(len(self.referred) << 5) | (1 if self.kind == INTERMEDIATE_GENERIC else 0)])
        out += b''.join(r.to_bytes(size, 'big') for r in self.referred)
        return out + bytes([1]) + struct.pack('>I', self.length)


def page_info(width, height, default_black=False, refinements=False, stripe=None):
    flags = 0x40 | (0x04 if default_black else 0) | (0x02 if refinements else 0) | 0x01
    striping = 0x8000 | stripe if stripe else 0
    return struct.pack('>IIIIBH', width, height, 0, 0, flags, striping)


def region_info(width, height, x, y, op):
    return struct.pack('>IIIIB', width, height, x, y, op)


def generic_data(bits, x=0, y=0, op=OR, template=0, at=None, tpgdon=False, unknown_rows=False):
    """A generic region segment's data; one of unknown rows declares the largest height, and ends with the rows it has."""
    at = at or GENERIC_AT[template]
    head = region_info(bits.shape[1], UNKNOWN if unknown_rows else bits.shape[0], x, y, op) + bytes([(template << 1) | (8 if tpgdon else 0)])
    head += b''.join(struct.pack('>bb', dx, dy) for dx, dy in at)
    coded = encode_generic(bits, template, at, tpgdon)
    return head + coded + (struct.pack('>I', bits.shape[0]) if unknown_rows else b'')


def mmr_data(fax, width, height, x=0, y=0, op=OR):
    return region_info(width, height, x, y, op) + bytes([1]) + fax


def refinement_data(bits, reference, x, y, op, template, tpgron, at=((-1, -1), (-1, -1))):
    head = region_info(bits.shape[1], bits.shape[0], x, y, op) + bytes([template | (2 if tpgron else 0)])
    if template == 0:
        head += b''.join(struct.pack('>bb', dx, dy) for dx, dy in at)
    return head + encode_refinement(bits, reference, template, list(at), tpgron)


def embedded(segments):
    return b''.join(s.header() + s.data for s in segments)


def file_of(segments, sequential=True):
    header = b'\x97JB2\r\n\x1a\n' + bytes([1 if sequential else 0]) + struct.pack('>I', 1)
    segments = segments + [Segment(segments[-1].number + 1, END_OF_FILE, b'')]
    if sequential:
        return header + embedded(segments)
    return header + b''.join(s.header() for s in segments) + b''.join(s.data for s in segments)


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


def page_segments(width, height, segments, **flags):
    """A page: its information segment, the segments given, its end."""
    all_segments = [Segment(0, PAGE_INFO, page_info(width, height, **flags))] + segments
    return all_segments + [Segment(all_segments[-1].number + 1, END_OF_PAGE, b'')]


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


def read_pbm(path):
    raw = path.read_bytes()
    fields, at = [], 0
    while len(fields) < 3:
        while raw[at:at + 1].isspace():
            at += 1
        if raw[at:at + 1] == b'#':
            at = raw.index(b'\n', at)
            continue
        start = at
        while not raw[at:at + 1].isspace():
            at += 1
        fields.append(raw[start:at])
    if fields[0] != b'P4':
        raise SystemExit(f'{path}: not a binary PBM')
    width, height = int(fields[1]), int(fields[2])
    rows = np.frombuffer(raw[at + 1:], np.uint8).reshape(height, -1)
    return np.unpackbits(rows, axis=1)[:, :width]


def write_pbm(path, bits):
    height, width = bits.shape
    path.write_bytes(f'P4\n{width} {height}\n'.encode('ascii') + np.packbits(bits, axis=1).tobytes())


# The cases jbig2dec 0.20 decodes otherwise than T.88 says. Their PBM is the image coded, which PDFBox must decode them
# to, and the script requires jbig2dec still to differ, so a jbig2dec that comes to agree takes the reference back.
JBIG2DEC_DIFFERS = {
    'refine-page-offset': 'jbig2dec refines against the whole page at the region\'s own coordinates (jbig2_refinement.c: '
                          '"TODO: subset the image if appropriate"), where 7.4.7.4 takes the page restricted to the region',
    'refine-page-template1-tpgr': 'jbig2dec codes template 1\'s SLTP bit in the context of the reference pixel right of the '
                                  'centre (0x40 in jbig2_refinement.c), where 6.3.5.6 (Figure 15) has the centre pixel, as for '
                                  'template 0, and as PDFBox and PDFium (JBig2_GrrdProc.cpp, its 0x0008) read it',
    'refine-intermediate': 'jbig2dec does not implement intermediate generic regions ("unhandled segment type '
                           '\'intermediate generic region\' (NYI)")',
}


PDFBOX = 'Apache PDFBox jbig2-imageio 3.0.5 (Maven Central, SHA-256 pinned in the Dockerfile)'


def pdfbox(path, out):
    """PDFBox's decode of path, or the reason it gives for not decoding it."""
    run = subprocess.run(['java', '-cp', '/tools/jbig2-imageio.jar', '/tools/Decode.java', str(path), str(out)],
                         capture_output=True, text=True)
    if run.returncode != 0:
        return (run.stderr.strip().splitlines() or ['no message'])[0]
    return read_pbm(out)


def jbig2dec(path, out, is_embedded):
    subprocess.run(['jbig2dec', '-q', '-t', 'pbm', *(['-e'] if is_embedded else []), '-o', str(out), str(path)], check=True)
    return read_pbm(out)


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for old in list(OUT.glob('*.jb2')) + list(OUT.glob('*.pbm')):
        old.unlink()
    dec = subprocess.run(['jbig2dec', '--version'], capture_output=True, text=True).stdout.strip()
    enc = subprocess.run(['jbig2', '--version'], capture_output=True, text=True)
    enc = (enc.stdout + enc.stderr).strip().splitlines()[0]
    entries = {}
    pdfbox_says = {}
    picture = coffee()
    with tempfile.TemporaryDirectory() as work:
        work = pathlib.Path(work)
        Image.fromarray((1 - picture) * 255).convert('1').save(work / 'coffee.png')
        produced = []
        for name, options, is_embedded, what in (
                ('jbig2enc-generic', [], False, 'a file, generic region, template 0'),
                ('jbig2enc-generic-tpgd', ['-d'], False, 'a file, generic region, template 0, typical prediction'),
                ('jbig2enc-generic-pdf', ['-p'], True, 'PDF\'s embedded stream (-p), generic region, template 0')):
            coded = subprocess.run(['jbig2', *options, str(work / 'coffee.png')], capture_output=True, check=True).stdout
            produced.append((name, coded, is_embedded, picture,
                             f'the thresholded coffee crop coded by jbig2enc {" ".join(options)}: {what}'.replace('  ', ' ')))
        for name, coded, is_embedded, expected, what in produced + cases():
            source = OUT / f'{name}.jb2'
            source.write_bytes(coded)
            decoded = jbig2dec(source, OUT / f'{name}.pbm', is_embedded)
            if name in JBIG2DEC_DIFFERS:
                if decoded.shape == expected.shape and np.array_equal(decoded, expected):
                    raise SystemExit(f'{name}: jbig2dec now gives back the image coded; take its PBM as the reference')
                write_pbm(OUT / f'{name}.pbm', expected)
            elif decoded.shape != expected.shape:
                raise SystemExit(f'{name}: jbig2dec gives a page of {decoded.shape}, not {expected.shape}')
            elif not np.array_equal(decoded, expected):
                rows, columns = np.nonzero(decoded != expected)
                raise SystemExit(f'{name}: jbig2dec does not give back the image coded: {len(rows)} pixels differ, the first at '
                                 f'row {rows[0]}, column {columns[0]}')
            second = pdfbox(source, work / f'{name}.pdfbox.pbm')
            if isinstance(second, str):
                pdfbox_says[name] = f'does not decode it: {second}'
            elif second.shape != expected.shape:
                pdfbox_says[name] = f'gives a page of {second.shape}, not {expected.shape}'
            elif not np.array_equal(second, expected):
                pdfbox_says[name] = f'differs in {np.count_nonzero(second != expected)} pixels'
            if name in JBIG2DEC_DIFFERS and name in pdfbox_says:
                raise SystemExit(f'{name}: jbig2dec departs from T.88 here, and PDFBox {pdfbox_says[name]}')
            coder = 'jbig2enc' if name.startswith('jbig2enc') else 'scripts/jbig2-references/make-references.py'
            licence = ('CC0 by the photographer (Rachel Michetti), as Photographs/references.json records' if 'coffee' in what
                       else 'no licence needed: generated pixels')
            entries[f'{name}.jb2'] = {
                'origin': 'skimage.data.coffee (Pragmatic.Imaging.Tests/References/Photographs/coffee.png), thresholded at 110'
                          if 'coffee' in what else 'synthetic, drawn by the script',
                'licence': licence,
                'producedBy': f'{coder} ({enc if coder == "jbig2enc" else "its own MQ coder"}): {what}',
                'embedded': is_embedded,
                'date': TODAY,
            }
            entries[f'{name}.pbm'] = {
                'origin': f'{name}.jb2',
                'licence': licence,
                'producedBy': f'the image the script coded, which {PDFBOX} decodes it to; not jbig2dec\'s decode: {JBIG2DEC_DIFFERS[name]}'
                              if name in JBIG2DEC_DIFFERS
                              else f'{dec}: jbig2dec -t pbm{" -e" if is_embedded else ""}, checked by the script to be the image coded; '
                                   + (f'PDFBox {pdfbox_says[name]}' if name in pdfbox_says else f'{PDFBOX} decodes it alike'),
                'date': TODAY,
            }
    manifest = {
        'about': 'Every reference in this directory, with what produced it. Regenerate with '
                 'scripts/jbig2-references (its Dockerfile); a reference is never produced by the code it checks.',
        'references': dict(sorted(entries.items())),
    }
    (OUT / 'references.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8', newline='\n')
    print(f'{len(entries)} files written to {OUT}')
    for name, what in sorted(pdfbox_says.items()):
        print(f'PDFBox on {name}: {what}')


if __name__ == '__main__':
    main()
