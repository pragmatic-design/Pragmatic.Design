"""The coders of symbol dictionaries, text regions, pattern dictionaries and halftone regions (T.88 6.4 to 6.7), run
backwards, for the references: the integer coders of Annex A, the Huffman tables of Annex B, and a forward placement of
the symbols and patterns, which gives the page each stream is expected to decode to. jbig2dec and PDFBox then decode
every stream, and make-references.py stops unless one of them gives that page back."""

import struct

import numpy as np

from coding import MqEncoder, generic_into, refinement_into

# Annex B, as jbig2dec 0.20 lists them (jbig2_hufftab.c): (prefix length, range length, low), then the lower line, the
# upper line and, for the tables that have one, the out-of-band line. A prefix length of 0 is a line the table lacks.
B1 = ([(1, 4, 0), (2, 8, 16), (3, 16, 272)], (0, -1), (3, 65808), None)
B2 = ([(1, 0, 0), (2, 0, 1), (3, 0, 2), (4, 3, 3), (5, 6, 11)], (0, -1), (6, 75), 6)
B4 = ([(1, 0, 1), (2, 0, 2), (3, 0, 3), (4, 3, 4), (5, 6, 12)], (0, -1), (5, 76), None)
B6 = ([(5, 10, -2048), (4, 9, -1024), (4, 8, -512), (4, 7, -256), (5, 6, -128), (5, 5, -64), (4, 5, -32), (2, 7, 0),
       (3, 7, 128), (3, 8, 256), (4, 9, 512), (4, 10, 1024)], (6, -2049), (6, 2048), None)
B8 = ([(8, 3, -15), (9, 1, -7), (8, 1, -5), (9, 0, -3), (7, 0, -2), (4, 0, -1), (2, 1, 0), (5, 0, 2), (6, 0, 3), (3, 4, 4),
       (6, 1, 20), (4, 4, 22), (4, 5, 38), (5, 6, 70), (5, 7, 134), (6, 7, 262), (7, 8, 390), (6, 10, 646)], (9, -16), (9, 1670), 2)
B11 = ([(1, 0, 1), (2, 1, 2), (4, 0, 4), (4, 1, 5), (5, 1, 7), (5, 2, 9), (6, 2, 13), (7, 2, 17), (7, 3, 21), (7, 4, 29),
        (7, 5, 45), (7, 6, 77)], (0, -1), (7, 141), None)
B15 = ([(7, 4, -24), (6, 2, -8), (5, 1, -4), (4, 0, -2), (3, 0, -1), (1, 0, 0), (3, 0, 1), (4, 0, 2), (5, 1, 3), (6, 2, 5),
        (7, 4, 9)], (7, -25), (7, 25), None)


class BitWriter:
    def __init__(self):
        self.bits = []

    def write(self, value, count):
        self.bits.extend((value >> i) & 1 for i in range(count - 1, -1, -1))

    def align(self):
        while len(self.bits) % 8:
            self.bits.append(0)

    def raw(self, data):
        self.align()
        for byte in data:
            self.write(byte, 8)

    def done(self):
        self.align()
        return bytes(np.packbits(np.array(self.bits, dtype=np.uint8)).tobytes()) if self.bits else b''


class Huffman:
    """A table of Annex B with its codes assigned as B.3 assigns them, to write values with."""

    def __init__(self, table):
        lines, lower, upper, oob = table
        self.entries = [(p, r, low, 'normal') for p, r, low in lines]
        if lower is not None:
            self.entries += [(lower[0], 32, lower[1], 'lower'), (upper[0], 32, upper[1], 'upper')]
        if oob is not None:
            self.entries.append((oob, 0, 0, 'oob'))
        longest = max(p for p, *_ in self.entries)
        count = [0] * (longest + 1)
        for p, *_ in self.entries:
            if p:
                count[p] += 1
        self.codes = [None] * len(self.entries)
        first = 0
        for length in range(1, longest + 1):
            first = (first + count[length - 1]) << 1 if length > 1 else 0
            code = first
            for i, (p, *_) in enumerate(self.entries):
                if p == length:
                    self.codes[i] = code
                    code += 1

    def write(self, out, value):
        """value, or the out-of-band value for None."""
        for i, (p, r, low, kind) in enumerate(self.entries):
            if not p:
                continue
            if kind == 'oob' and value is None:
                out.write(self.codes[i], p)
                return
            if value is None or kind == 'oob':
                continue
            if (kind == 'normal' and low <= value < low + (1 << r)) or (kind == 'lower' and value <= low) or \
                    (kind == 'upper' and value >= low):
                out.write(self.codes[i], p)
                out.write(low - value if kind == 'lower' else value - low, r)
                return
        raise SystemExit(f'no line of the table codes {value}')


def table_segment(lines, low, high, prefix_bits, range_bits, lower, upper, oob):
    """A table segment (7.4.13) and the table it codes, its lines from low to high."""
    out = BitWriter()
    for p, r in lines:
        out.write(p, prefix_bits)
        out.write(r, range_bits)
    out.write(lower, prefix_bits)
    out.write(upper, prefix_bits)
    if oob is not None:
        out.write(oob, prefix_bits)
    flags = (1 if oob is not None else 0) | ((prefix_bits - 1) << 1) | ((range_bits - 1) << 4)
    data = bytes([flags]) + struct.pack('>ii', low, high) + out.done()
    current, full = low, []
    for p, r in lines:
        full.append((p, r, current))
        current += 1 << r
    if current < high:
        raise SystemExit('the table segment\'s lines do not reach its high value')
    return data, (full, (lower, low - 1), (upper, high), oob)


class Integers:
    """An IAx coder (A.2), its 512 contexts its own; None codes the out-of-band value."""

    RANGES = ((0, 2, 0), (1, 4, 4), (2, 6, 20), (3, 8, 84), (4, 12, 340), (5, 32, 4436))

    def __init__(self):
        self.contexts = bytearray(512)

    def encode(self, coder, value):
        prev = 1

        def bit(d):
            nonlocal prev
            coder.encode(self.contexts, prev, d)
            prev = (prev << 1) | d if prev < 256 else (((prev << 1) | d) & 511) | 256

        sign, magnitude = (1, 0) if value is None else (int(value < 0), abs(value))
        ones, length, offset = [r for r in self.RANGES if magnitude >= r[2]][-1]
        bit(sign)
        for _ in range(ones):
            bit(1)
        if ones < 5:
            bit(0)
        for i in range(length - 1, -1, -1):
            bit(((magnitude - offset) >> i) & 1)


class Ids:
    """The IAID coder (A.3) of symbol identifiers of length bits."""

    def __init__(self, length):
        self.length = length
        self.contexts = bytearray(1 << (length + 1))

    def encode(self, coder, value):
        prev = 1
        for i in range(self.length - 1, -1, -1):
            d = (value >> i) & 1
            coder.encode(self.contexts, prev, d)
            prev = (prev << 1) | d


def code_length(count):
    length = 0
    while (1 << length) < count:
        length += 1
    return length


def compose(page, bits, x, y, op):
    """bits combined into page with its top left at (x, y), clipped, with an operator of 7.4.1.5."""
    h, w = bits.shape
    x0, y0, x1, y1 = max(x, 0), max(y, 0), min(x + w, page.shape[1]), min(y + h, page.shape[0])
    if x0 >= x1 or y0 >= y1:
        return
    area = page[y0:y1, x0:x1]
    region = bits[y0 - y:y1 - y, x0 - x:x1 - x]
    page[y0:y1, x0:x1] = [area | region, area & region, area ^ region, 1 - (area ^ region), region][op]


# REFCORNER (7.4.3.1.1).
BOTTOMLEFT, TOPLEFT, BOTTOMRIGHT, TOPRIGHT = range(4)


class Text:
    """A text region's layout (6.4.5): strips of instances, each instance a dict of the values it is coded with (dfs for
    a strip's first, ids for the others, curt, id, and refine: (rdw, rdh, rdx, rdy, bitmap) for a refined one)."""

    def __init__(self, width, height, first_dt, strips, corner=TOPLEFT, transposed=False, op=0, default=0, ds_offset=0,
                 log_strips=0, refine=False, rtemplate=0, rat=((-1, -1), (-1, -1))):
        self.width, self.height, self.first_dt, self.strips = width, height, first_dt, strips
        self.corner, self.transposed, self.op, self.default, self.ds_offset = corner, transposed, op, default, ds_offset
        self.log_strips, self.refine, self.rtemplate, self.rat = log_strips, refine, rtemplate, list(rat)

    @property
    def instances(self):
        return sum(len(s[1]) for s in self.strips)

    def place(self, symbols):
        """The region the layout decodes to (6.4.5 forward): the page each stream of it is expected to give."""
        page = np.full((self.height, self.width), self.default, np.uint8)
        stript, firsts, n = -self.first_dt << self.log_strips, 0, 1 << self.log_strips
        for dt, instances in self.strips:
            stript += dt * n
            curs = 0
            for k, inst in enumerate(instances):
                if k == 0:
                    firsts += inst['dfs']
                    curs = firsts
                else:
                    curs += inst['ids'] + self.ds_offset
                t = stript + inst.get('curt', 0)
                bits = inst['refine'][4] if inst.get('refine') else symbols[inst['id']]
                h, w = bits.shape
                right, bottom = self.corner in (TOPRIGHT, BOTTOMRIGHT), self.corner in (BOTTOMLEFT, BOTTOMRIGHT)
                if not self.transposed and right:
                    curs += w - 1
                elif self.transposed and bottom:
                    curs += h - 1
                along, across = (t, curs) if self.transposed else (curs, t)
                compose(page, bits, along - (w - 1 if right else 0), across - (h - 1 if bottom else 0), self.op)
                if not self.transposed and not right:
                    curs += w - 1
                elif self.transposed and not bottom:
                    curs += h - 1
        return page


def text_arithmetic(coder, text, symbols, ints, ids, gr_contexts):
    """A text region's values (6.4.6 to 6.4.11) into an MQ coder; ints holds the IAx coders by name, so a symbol
    dictionary's aggregates can share theirs."""
    ints['dt'].encode(coder, text.first_dt)
    for dt, instances in text.strips:
        ints['dt'].encode(coder, dt)
        for k, inst in enumerate(instances):
            ints['fs' if k == 0 else 'ds'].encode(coder, inst['dfs'] if k == 0 else inst['ids'])
            if text.log_strips:
                ints['it'].encode(coder, inst.get('curt', 0))
            ids.encode(coder, inst['id'])
            if text.refine:
                ints['ri'].encode(coder, 1 if inst.get('refine') else 0)
            if inst.get('refine'):
                rdw, rdh, rdx, rdy, bits = inst['refine']
                for name, value in (('rdw', rdw), ('rdh', rdh), ('rdx', rdx), ('rdy', rdy)):
                    ints[name].encode(coder, value)
                refinement_into(coder, gr_contexts, bits, symbols[inst['id']], (rdw >> 1) + rdx, (rdh >> 1) + rdy,
                                text.rtemplate, text.rat)
        ints['ds'].encode(coder, None)


def text_integers():
    return {name: Integers() for name in ('dt', 'fs', 'ds', 'it', 'ri', 'rdw', 'rdh', 'rdx', 'rdy')}


def text_huffman(out, text, symbols, tables, symbol_code, gr_contexts):
    """A text region's values (6.4.6 to 6.4.11) with Huffman tables, keyed fs, ds, dt, rdw, rdh, rdx, rdy, rsize;
    symbol_code writes an identifier. A refined bitmap is its own MQ stream, after its size, at a byte boundary."""
    tables['dt'].write(out, text.first_dt)
    for dt, instances in text.strips:
        tables['dt'].write(out, dt)
        for k, inst in enumerate(instances):
            tables['fs' if k == 0 else 'ds'].write(out, inst['dfs'] if k == 0 else inst['ids'])
            if text.log_strips:
                out.write(inst.get('curt', 0), text.log_strips)
            symbol_code(out, inst['id'])
            if text.refine:
                out.write(1 if inst.get('refine') else 0, 1)
            if inst.get('refine'):
                rdw, rdh, rdx, rdy, bits = inst['refine']
                for name, value in (('rdw', rdw), ('rdh', rdh), ('rdx', rdx), ('rdy', rdy)):
                    tables[name].write(out, value)
                coder = MqEncoder()
                refinement_into(coder, gr_contexts, bits, symbols[inst['id']], (rdw >> 1) + rdx, (rdh >> 1) + rdy,
                                text.rtemplate, text.rat)
                data = coder.flush()
                tables['rsize'].write(out, len(data))
                out.raw(data)
        tables['ds'].write(out, None)
