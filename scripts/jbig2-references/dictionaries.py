"""Symbol dictionaries, text region segments, pattern dictionaries and halftone regions (T.88 7.4.2 to 7.4.5), coded by
the procedures of symbols.py; each function gives a segment's data and what it decodes to."""

import struct

import numpy as np

from coding import MqEncoder, generic_into, refinement_into
from symbols import (B1, B2, B4, B6, B8, B11, B15, BitWriter, Huffman, Ids, Integers, code_length, compose, text_arithmetic,
                     text_huffman, text_integers)

GENERIC_AT = {0: [(3, -1), (-3, -1), (2, -2), (-2, -2)], 1: [(3, -1)], 2: [(2, -1)], 3: [(2, -1)]}


def region_info(width, height, x, y, op):
    return struct.pack('>IIIIB', width, height, x, y, op)


def adaptive(at):
    return b''.join(struct.pack('>bb', dx, dy) for dx, dy in at)


class Generic:
    """A new symbol coded with the generic region procedure."""

    def __init__(self, bits):
        self.bits = bits


class Refined:
    """A new symbol that refines symbol id, with no change of size (6.5.8.2.2)."""

    def __init__(self, ident, rdx, rdy, bits):
        self.ident, self.rdx, self.rdy, self.bits = ident, rdx, rdy, bits


class Aggregate:
    """A new symbol that is a text region of the symbols before it (6.5.8.2.1); its bitmap is where they land."""

    def __init__(self, text):
        self.text, self.bits = text, None


def dictionary(classes, inputs, exports, template=0, at=None, refagg=False, rtemplate=0, rat=((-1, -1), (-1, -1)),
               huffman=False, dw_table=None, retain=False, use=None):
    """A symbol dictionary segment (7.4.2): classes is a list of height classes, each a list of new symbols of one
    height in coding order; exports the run lengths (6.5.10), starting with symbols not exported. dw_table is a custom
    table's (table, its index among the referred tables); use is the coder state a dictionary retained."""
    at = at or GENERIC_AT[template]
    count = len(inputs) + sum(len(c) for c in classes)
    symbols = list(inputs)
    gb, gr = (bytearray(use[0]), bytearray(use[1])) if use else (bytearray(1 << 16), bytearray(1 << 13))
    coder, out = MqEncoder(), BitWriter()
    ints = {name: Integers() for name in ('dh', 'dw', 'ex', 'ai', 'rdx', 'rdy')}
    text_ints = text_integers()
    text_ints['rdx'], text_ints['rdy'] = ints['rdx'], ints['rdy']
    ids = Ids(code_length(count))
    length = max(1, code_length(count)) if huffman else code_length(count)
    dh, dw = Huffman(B4), Huffman(dw_table[0] if dw_table else B2)
    tables = {'fs': Huffman(B6), 'ds': Huffman(B8), 'dt': Huffman(B11), 'rdw': Huffman(B15), 'rdh': Huffman(B15),
              'rdx': Huffman(B15), 'rdy': Huffman(B15), 'rsize': Huffman(B1)}

    def value(name, table, v):
        if huffman:
            table.write(out, v)
        else:
            ints[name].encode(coder, v)

    def size(symbol):
        return (symbol.text.height, symbol.text.width) if isinstance(symbol, Aggregate) else symbol.bits.shape

    height = 0
    for symbols_of_class in classes:
        value('dh', dh, size(symbols_of_class[0])[0] - height)
        height = size(symbols_of_class[0])[0]
        width, collective = 0, []
        for symbol in symbols_of_class:
            w = size(symbol)[1]
            value('dw', dw, w - width)
            width = w
            if not refagg:
                if huffman:
                    collective.append(symbol.bits)
                else:
                    generic_into(coder, gb, symbol.bits, template, at)
            elif isinstance(symbol, Aggregate):
                value('ai', Huffman(B1), symbol.text.instances)
                if huffman:
                    text_huffman(out, symbol.text, symbols, tables, lambda o, i: o.write(i, length), gr)
                else:
                    text_arithmetic(coder, symbol.text, symbols, text_ints, ids, gr)
                symbol.bits = symbol.text.place(symbols)
            else:
                value('ai', Huffman(B1), 1)
                if huffman:
                    out.write(symbol.ident, length)
                    Huffman(B15).write(out, symbol.rdx)
                    Huffman(B15).write(out, symbol.rdy)
                    bitmap = MqEncoder()
                    refinement_into(bitmap, gr, symbol.bits, symbols[symbol.ident], symbol.rdx, symbol.rdy, rtemplate, rat)
                    data = bitmap.flush()
                    Huffman(B1).write(out, len(data))
                    out.raw(data)
                else:
                    ids.encode(coder, symbol.ident)
                    ints['rdx'].encode(coder, symbol.rdx)
                    ints['rdy'].encode(coder, symbol.rdy)
                    refinement_into(coder, gr, symbol.bits, symbols[symbol.ident], symbol.rdx, symbol.rdy, rtemplate, rat)
            symbols.append(symbol.bits)
        value('dw', dw, None)
        if collective:
            # 6.5.9: an uncompressed collective bitmap, BMSIZE 0.
            Huffman(B1).write(out, 0)
            out.align()
            for row in np.hstack(collective):
                out.raw(np.packbits(row).tobytes())
    for run in exports:
        value('ex', Huffman(B1), run)

    flags = (1 if huffman else 0) | (2 if refagg else 0) | ((3 if dw_table else 0) << 4) | (0x100 if use else 0) | \
            (0x200 if retain else 0) | (template << 10) | (rtemplate << 12)
    head = struct.pack('>H', flags)
    if not huffman:
        head += adaptive(at)
    if refagg and rtemplate == 0:
        head += adaptive(rat)
    exported, index, on = [], 0, False
    for run in exports:
        if on:
            exported += symbols[index:index + run]
        index, on = index + run, not on
    head += struct.pack('>II', len(exported), count - len(inputs))
    return head + (out.done() if huffman else coder.flush()), exported, (bytes(gb), bytes(gr))


def symbol_code_table(out, lengths):
    """7.4.3.1.7: the lengths of the 35 run codes, the symbols' code lengths in them, to a byte boundary; and the
    symbols' code table."""
    run_lengths = [5] * 29 + [6] * 6
    for length in run_lengths:
        out.write(length, 4)
    runs = Huffman(([(p, 0, i) for i, p in enumerate(run_lengths)], None, None, None))
    i = 0
    while i < len(lengths):
        same = 1
        while i + same < len(lengths) and lengths[i + same] == lengths[i]:
            same += 1
        if lengths[i] == 0 and same >= 3:
            n = min(same, 138)
            runs.write(out, 33 if n <= 10 else 34)
            out.write(n - 3, 3) if n <= 10 else out.write(n - 11, 7)
            i += n
        elif i > 0 and lengths[i] == lengths[i - 1] and same >= 3:
            n = min(same, 6)
            runs.write(out, 32)
            out.write(n - 3, 2)
            i += n
        else:
            runs.write(out, lengths[i])
            i += 1
    out.align()
    return Huffman(([(p, 0, i) for i, p in enumerate(lengths)], None, None, None))


def text_region(text, symbols, x, y, op, huffman=False, fs_table=None):
    """A text region segment (7.4.3) and the region it decodes to; with Huffman coding, symbols that no instance uses
    get no code."""
    flags = (1 if huffman else 0) | (2 if text.refine else 0) | (text.log_strips << 2) | (text.corner << 4) | \
            (0x40 if text.transposed else 0) | (text.op << 7) | (0x200 if text.default else 0) | \
            ((text.ds_offset & 0x1F) << 10) | (text.rtemplate << 15)
    head = region_info(text.width, text.height, x, y, op) + struct.pack('>H', flags)
    if huffman:
        head += struct.pack('>H', (3 if fs_table else 0) | (1 << 6) | (1 << 8) | (1 << 10) | (1 << 12))
    if text.refine and text.rtemplate == 0:
        head += adaptive(text.rat)
    head += struct.pack('>I', text.instances)
    gr = bytearray(1 << 13)
    if huffman:
        out = BitWriter()
        used = sorted({inst['id'] for _, instances in text.strips for inst in instances})
        lengths = [code_length(len(used)) if i in used else 0 for i in range(len(symbols))]
        codes = symbol_code_table(out, lengths)
        tables = {'fs': Huffman(fs_table or B6), 'ds': Huffman(B8), 'dt': Huffman(B11), 'rdw': Huffman(B15),
                  'rdh': Huffman(B15), 'rdx': Huffman(B15), 'rdy': Huffman(B15), 'rsize': Huffman(B1)}
        text_huffman(out, text, symbols, tables, codes.write, gr)
        coded = out.done()
    else:
        coder = MqEncoder()
        text_arithmetic(coder, text, symbols, text_integers(), Ids(code_length(len(symbols))), gr)
        coded = coder.flush()
    return head + coded, text.place(symbols)


def pattern_dictionary(patterns, template=0):
    """A pattern dictionary segment (7.4.4): its patterns side by side in one generic region (6.7.5)."""
    height, width = patterns[0].shape
    at = [(-width, 0), (-3, -1), (2, -2), (-2, -2)][:4 if template == 0 else 1]
    coder = MqEncoder()
    generic_into(coder, bytearray(1 << 16), np.hstack(patterns), template, at)
    return bytes([template << 1, width, height]) + struct.pack('>I', len(patterns) - 1) + coder.flush()


def halftone(width, height, x, y, op, patterns, values, grid, step, template=0, skip=False, combine=0, default=0):
    """A halftone region segment (7.4.5) and the region it decodes to: values[m][n] the pattern of each grid cell, grid
    its origin and step its vector, in 256ths of a pixel (6.6.5)."""
    (gx, gy), (rx, ry) = grid, step
    values = np.array(values, dtype=np.int64)
    gh, gw = values.shape
    ph, pw = patterns[0].shape
    place = [[((gx + m * ry + n * rx) >> 8, (gy + m * rx - n * ry) >> 8) for n in range(gw)] for m in range(gh)]
    mask = np.zeros((gh, gw), np.uint8)
    if skip:
        for m in range(gh):
            for n in range(gw):
                px, py = place[m][n]
                mask[m, n] = int(px + pw <= 0 or px >= width or py + ph <= 0 or py >= height)
        values = values * (1 - mask)
    page = np.full((height, width), default, np.uint8)
    for m in range(gh):
        for n in range(gw):
            compose(page, patterns[values[m, n]], *place[m][n], combine)

    # Annex C.5 backwards: Gray-coded bitplanes, the most significant first, in one coder.
    planes = code_length(len(patterns))
    at = [(3 if template <= 1 else 2, -1), (-3, -1), (2, -2), (-2, -2)][:4 if template == 0 else 1]
    coder, contexts = MqEncoder(), bytearray(1 << 16)
    for j in range(planes - 1, -1, -1):
        plane = ((values >> j) ^ (values >> (j + 1))) & 1
        generic_into(coder, contexts, plane.astype(np.uint8), template, at, mask if skip else None)
    flags = (template << 1) | (8 if skip else 0) | (combine << 4) | (0x80 if default else 0)
    data = region_info(width, height, x, y, op) + bytes([flags]) + struct.pack('>IIiiHH', gw, gh, gx, gy, rx, ry)
    return data + coder.flush(), page
