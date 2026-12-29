"""JBIG2 segments (T.88 7.2) and the data of generic and refinement regions (7.4.6, 7.4.7), coded by the script's own MQ
coder (coding.py): what the cases of make-references.py are built from."""

import struct

import numpy as np

from coding import GENERIC, GENERIC_AT, GENERIC_SLTP, PAD, REFINEMENT, REFINEMENT_SLTP, MqEncoder, offsets, padded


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



def page_segments(width, height, segments, **flags):
    """A page: its information segment, the segments given, its end."""
    all_segments = [Segment(0, PAGE_INFO, page_info(width, height, **flags))] + segments
    return all_segments + [Segment(all_segments[-1].number + 1, END_OF_PAGE, b'')]


def embedded_page(width, height, segments, expected, what, **flags):
    """A case's stream as PDF embeds it, and the rest of its case: whether embedded, the page expected, what it holds."""
    return embedded(page_segments(width, height, segments, **flags)), True, expected, what

